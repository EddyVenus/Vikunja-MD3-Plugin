using System.Net;
using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Plugin.Testing.Fakes;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using NUnit.Framework;
using VikunjaPlugin.Api;
using VikunjaPlugin.Widgets;

namespace VikunjaPlugin.Tests;

[TestFixture]
public sealed class WidgetSourceTests
{
	private const string OneOpenOneDone = """[{"id":1,"title":"Open","done":false},{"id":2,"title":"Done","done":true}]""";

	[TestCase("""{}""", null)]
	[TestCase("""{"source":"all"}""", null)]
	[TestCase("""{"source":"12"}""", 12L)]
	[TestCase("""{"source":"-3"}""", -3L)]
	[TestCase("""{"source":"0"}""", null)]
	[TestCase("""{"source":"twelve"}""", null)]
	[TestCase("""{"source":12}""", null)]
	public void A_widget_without_a_valid_source_lists_every_open_task(string json, long? projectId)
	{
		using var document = JsonDocument.Parse(json);

		Assert.That(TaskSource.Read(document.RootElement).ProjectId, Is.EqualTo(projectId));
	}

	[Test]
	public async Task A_project_source_reads_that_project_and_drops_done_tasks_a_saved_filter_may_return()
	{
		var fake = new FakeVikunja { Respond = (_, _) => FakeVikunja.Tasks(OneOpenOneDone) };
		var store = new TaskStore(Client(fake), Serilog.Core.Logger.None, projectId: -3);

		await store.RefreshAsync(CancellationToken.None);

		Assert.That(fake.Requests.Single().Path, Does.StartWith("/api/v2/projects/-3/tasks?filter="));
		Assert.That(store.Tasks.Peek().Select(task => task.Id), Is.EqualTo(OnlyFirst));
	}

	[TestCase(HttpStatusCode.NotFound)]
	[TestCase(HttpStatusCode.Forbidden)]
	public async Task A_deleted_or_unshared_project_says_so_and_shows_no_stale_tasks(HttpStatusCode status)
	{
		var fake = new FakeVikunja { Respond = (_, _) => FakeVikunja.Tasks(OneOpenOneDone) };
		var store = new TaskStore(Client(fake), Serilog.Core.Logger.None, projectId: 12);
		await store.RefreshAsync(CancellationToken.None);

		fake.Respond = (_, _) => new HttpResponseMessage(status);
		await store.RefreshAsync(CancellationToken.None);

		Assert.That(store.Status.Peek(), Is.EqualTo(StoreStatus.SourceGone));
		Assert.That(store.Tasks.Peek(), Is.Empty);
	}

	[Test]
	public void Forbidden_is_no_longer_reported_as_a_rejected_token()
	{
		var fake = new FakeVikunja { Respond = (_, _) => new HttpResponseMessage(HttpStatusCode.Forbidden) };

		var failure = Assert.ThrowsAsync<VikunjaException>(() => Client(fake).CompleteTaskAsync(1, CancellationToken.None));

		Assert.That(failure!.Reason, Is.EqualTo(VikunjaFailure.Forbidden));
	}

	[Test]
	public void Widgets_on_the_same_source_share_one_store_and_a_source_nobody_shows_is_dropped()
	{
		var stores = new TaskStores(Client(new FakeVikunja()), Serilog.Core.Logger.None);

		var first = stores.Acquire(new TaskSource(12));
		var second = stores.Acquire(new TaskSource(12));
		var other = stores.Acquire(TaskSource.All);

		Assert.That(second.Store, Is.SameAs(first.Store));
		Assert.That(stores.Snapshot(), Has.Count.EqualTo(2));

		first.Dispose();
		first.Dispose();
		Assert.That(stores.Snapshot(), Has.Count.EqualTo(2));

		second.Dispose();
		other.Dispose();
		Assert.That(stores.Snapshot(), Is.Empty);
	}

	[Test]
	public async Task A_task_checked_in_one_widget_leaves_every_other_widget_that_shows_it()
	{
		var fake = new FakeVikunja
		{
			Respond = (method, _) => method == HttpMethod.Patch
				? FakeVikunja.Json("""{"id":1,"title":"Open","done":true}""")
				: FakeVikunja.Tasks("""[{"id":1,"title":"Open"},{"id":5,"title":"Other"}]"""),
		};
		var stores = new TaskStores(Client(fake), Serilog.Core.Logger.None);
		using var project = stores.Acquire(new TaskSource(12));
		using var all = stores.Acquire(TaskSource.All);
		await project.Store.RefreshAsync(CancellationToken.None);
		await all.Store.RefreshAsync(CancellationToken.None);

		await project.Store.CompleteAsync(1, CancellationToken.None);

		Assert.That(all.Store.Tasks.Peek().Select(task => task.Id), Is.EqualTo(OnlyFive));
	}

	[Test]
	public async Task Closing_a_tile_releases_its_source()
	{
		var (plugin, stores) = PluginIntegrationTests.Plugin();
		var context = new FakeWidgetTypeProviderContext();
		await plugin.InitializeAsync(context);
		var readOnly = context.WidgetTypes.Keys.First(key => key.EndsWith(PluginIntegration.ReadOnlyWidgetId, StringComparison.Ordinal));

		var session = await plugin.CreateSessionAsync(
			PluginIntegrationTests.Request(UiSurfaceKinds.Widget, readOnly, data: new { source = "12" }), CancellationToken.None);
		Assert.That(stores.Snapshot(), Has.Count.EqualTo(1));

		await session!.DisposeAsync();
		Assert.That(stores.Snapshot(), Is.Empty);
	}

	[Test]
	public void Projects_are_listed_by_path_and_saved_filters_come_last_with_a_badge()
	{
		VikunjaProject[] projects =
		[
			new(-2, "My Open Tasks"),
			new(3, "Work"),
			new(7, "Reports", ParentProjectId: 3),
			new(1, "Home"),
		];

		var options = TasksConfigView.ProjectOptions(projects).ToList();

		Assert.That(options.Select(option => option.Value), Is.EqualTo(ExpectedOrder));
		Assert.That(options.Single(option => option.Value == "7").Label, Is.EqualTo((LocalizedText)"Work / Reports"));
		Assert.That(options.Single(option => option.Value == "-2").Badge, Is.EqualTo((LocalizedText)Strings.Config.Source.FilterBadge()));
		Assert.That(options.Single(option => option.Value == "3").Badge.IsEmpty, Is.True);
	}

	[Test]
	public async Task Without_the_projects_permission_the_picker_explains_it_and_keeps_all_tasks_and_the_saved_choice()
	{
		var fake = new FakeVikunja { Respond = (_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized) };
		var hint = new UiState<LocalizedText>(Strings.Config.Source.Description());

		var options = await TasksConfigView.SourceOptionsAsync(Client(fake), "12", hint, CancellationToken.None);

		Assert.That(options.Select(option => option.Value), Is.EqualTo(AllAndTwelve));
		Assert.That(hint.Peek(), Is.EqualTo((LocalizedText)Strings.Config.Source.NeedsPermission()));
	}

	[Test]
	public async Task Every_page_of_projects_is_read()
	{
		var fake = new FakeVikunja
		{
			Respond = (_, path) => FakeVikunja.Tasks(
				path.Contains("page=1", StringComparison.Ordinal) ? """[{"id":1,"title":"A"}]""" : """[{"id":2,"title":"B"}]""",
				totalPages: 2),
		};

		var projects = await Client(fake).GetProjectsAsync(CancellationToken.None);

		Assert.That(projects.Select(project => project.Id), Is.EqualTo(OneAndTwo));
		Assert.That(fake.Requests[0].Path, Does.StartWith("/api/v2/projects?per_page="));
	}

	[Test]
	public async Task Saved_filters_repeated_on_every_page_are_listed_once()
	{
		var fake = new FakeVikunja
		{
			Respond = (_, path) => FakeVikunja.Tasks(
				path.Contains("page=1", StringComparison.Ordinal)
					? """[{"id":1,"title":"A"},{"id":-2,"title":"My filter"}]"""
					: """[{"id":2,"title":"B"},{"id":-2,"title":"My filter"}]""",
				totalPages: 2),
		};

		var projects = await Client(fake).GetProjectsAsync(CancellationToken.None);

		Assert.That(projects.Select(project => project.Id), Is.EqualTo(OneFilterTwo));
		Assert.DoesNotThrow(() => TasksConfigView.ProjectOptions(projects).ToList());
	}

	[Test]
	public async Task Done_tasks_a_saved_filter_returns_do_not_use_up_the_limit()
	{
		var fake = new FakeVikunja
		{
			Respond = (_, path) => FakeVikunja.Tasks(
				path.Contains("page=1", StringComparison.Ordinal)
					? """[{"id":1,"title":"Old","done":true},{"id":2,"title":"Old","done":true},{"id":3,"title":"Old","done":true}]"""
					: """[{"id":4,"title":"Open"},{"id":5,"title":"Open"}]""",
				totalPages: 2),
		};

		var tasks = await Client(fake).GetOpenTasksAsync(projectId: -3, limit: 3, CancellationToken.None);

		Assert.That(tasks.Select(task => task.Id), Is.EqualTo(FourAndFive));
	}

	[Test]
	public async Task A_saved_filter_that_is_gone_is_named_by_its_own_id()
	{
		var fake = new FakeVikunja { Respond = (_, _) => FakeVikunja.Tasks("[]") };
		var hint = new UiState<LocalizedText>(Strings.Config.Source.Description());

		var options = await TasksConfigView.SourceOptionsAsync(Client(fake), "-3", hint, CancellationToken.None);

		Assert.That(options.Single(option => option.Value == "-3").Label, Is.EqualTo((LocalizedText)Strings.Config.Source.UnknownFilter("2")));
	}

	[Test]
	public void A_closed_source_keeps_its_list_until_the_next_poll()
	{
		var stores = new TaskStores(Client(new FakeVikunja()), Serilog.Core.Logger.None);
		var first = stores.Acquire(new TaskSource(12));
		first.Store.Tasks.Value = [new VikunjaTask(1, "Kept", false)];
		first.Dispose();

		using var again = stores.Acquire(new TaskSource(12));
		Assert.That(again.Store, Is.SameAs(first.Store));
		Assert.That(again.Store.Tasks.Peek(), Has.Count.EqualTo(1));

		again.Dispose();
		stores.Prune();
		using var fresh = stores.Acquire(new TaskSource(12));
		Assert.That(fresh.Store, Is.Not.SameAs(first.Store));
	}

	private static readonly long[] OneFilterTwo = [1, -2, 2];
	private static readonly long[] FourAndFive = [4, 5];
	private static readonly long[] OnlyFirst = [1];
	private static readonly long[] OnlyFive = [5];
	private static readonly long[] OneAndTwo = [1, 2];
	private static readonly string[] ExpectedOrder = ["1", "3", "7", "-2"];
	private static readonly string[] AllAndTwelve = ["all", "12"];

	private static VikunjaClient Client(FakeVikunja fake)
	{
		var credentials = new VikunjaCredentials();
		credentials.Apply(new Uri("https://vikunja.test/api/v2/"), "secret-token");
		return new VikunjaClient(new HttpClient(fake), credentials);
	}
}
