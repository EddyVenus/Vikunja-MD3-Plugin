using MacroDeck.Ui.Components;
using MacroDeck.Ui.Testing;
using NUnit.Framework;
using VikunjaPlugin.Api;
using VikunjaPlugin.Widgets;

namespace VikunjaPlugin.Tests;

[TestFixture]
public sealed class TasksViewTests
{
	private static TaskStore StoreWith(params string[] titles)
	{
		var store = new FakeVikunja().CreateStore(out _);
		store.Tasks.Value = titles.Select((title, index) => new VikunjaTask(index + 1, title, false)).ToList();
		return store;
	}

	[Test]
	public void The_read_only_view_lists_titles_and_has_nothing_to_press()
	{
		var host = UiTestHost.Render(TasksView.Build(StoreWith("Buy milk", "Call Ana"), WidgetSettings.Default, onCheck: null));

		Assert.That(host.ByText("Buy milk"), Is.Not.Empty);
		Assert.That(host.ByText("Call Ana"), Is.Not.Empty);
		Assert.That(host.ByType("ui.button"), Is.Empty);
	}

	[Test]
	public void The_checklist_view_reports_the_pressed_task()
	{
		VikunjaTask? checkedTask = null;
		var host = UiTestHost.Render(TasksView.Build(StoreWith("Buy milk", "Call Ana"), WidgetSettings.Default, (task, _) =>
		{
			checkedTask = task;
			return Task.CompletedTask;
		}));

		host.ByType("ui.button")[1].Raise(UiComponentEvents.Press);

		Assert.That(checkedTask?.Title, Is.EqualTo("Call Ana"));
	}

	[Test]
	public void The_message_is_hidden_while_tasks_are_listed()
	{
		var store = StoreWith("Buy milk");
		store.Status.Value = StoreStatus.Unavailable;

		var host = UiTestHost.Render(TasksView.Build(store, WidgetSettings.Default, onCheck: null));

		Assert.That(host.Describe(), Does.Not.Contain("Widgets.Unavailable"));
	}

	[Test]
	public void A_checked_task_disappears_from_the_view_when_the_store_drops_it()
	{
		var store = StoreWith("Buy milk", "Call Ana");
		var host = UiTestHost.Render(TasksView.Build(store, WidgetSettings.Default, onCheck: null));

		store.Tasks.Value = store.Tasks.Peek().Where(t => t.Id != 1).ToList();

		Assert.That(host.ByText("Buy milk"), Is.Empty);
	}

	[Test]
	public void A_larger_font_fits_fewer_rows_in_the_same_tile()
	{
		var normal = new TasksView.RowLayout(WidgetSettings.Default, pressable: false).RowsThatFit(1.0);
		var large = new TasksView.RowLayout(WidgetSettings.Default with { FontScale = 2 }, pressable: false).RowsThatFit(1.0);

		Assert.That(normal, Is.EqualTo(5));
		Assert.That(large, Is.LessThan(normal));
	}

	[Test]
	public void A_smaller_card_fits_more_rows_and_a_taller_tile_fits_more_than_a_square_one()
	{
		var normal = new TasksView.RowLayout(WidgetSettings.Default, pressable: false);
		var slim = new TasksView.RowLayout(WidgetSettings.Default with { CardScale = 0.5 }, pressable: false);

		Assert.That(slim.RowsThatFit(1.0), Is.GreaterThan(normal.RowsThatFit(1.0)));
		Assert.That(normal.RowsThatFit(2.5), Is.GreaterThan(normal.RowsThatFit(1.0)));
	}

	[Test]
	public void At_least_one_row_is_always_drawn()
	{
		var huge = new TasksView.RowLayout(new WidgetSettings(2, 2), pressable: true);

		Assert.That(huge.RowsThatFit(0.5), Is.EqualTo(1));
	}

	[Test]
	public void A_header_costs_one_row_in_tall_tiles()
	{
		var layout = new TasksView.RowLayout(WidgetSettings.Default, pressable: false);

		Assert.That(layout.RowsThatFit(2.5, header: true), Is.LessThanOrEqualTo(layout.RowsThatFit(2.5)));
	}

	[TestCase(-1, "#6b7078")]
	[TestCase(0, "#6b7078")]
	[TestCase(1, "#51cf66")]
	[TestCase(2, "#ffe066")]
	[TestCase(3, "#fd7e14")]
	[TestCase(4, "#ff3b30")]
	[TestCase(5, "#ff3b30")]
	public void Priority_picks_gray_green_yellow_orange_then_red_for_urgent_and_do_now(int priority, string color)
	{
		Assert.That(TaskLabels.PriorityColor(priority), Is.EqualTo(color));
	}

	[Test]
	public void Priority_order_puts_overdue_first_then_do_now_down_to_low_and_unset_last()
	{
		var today = new DateOnly(2026, 12, 6);
		// Local noon, because overdue is decided on the local day; UTC noon is already the next day east of UTC+12.
		var yesterday = new DateTimeOffset(new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Local));
		var lastWeek = new DateTimeOffset(new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Local));
		var tomorrow = new DateTimeOffset(new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Local));
		// Store order: dated first by due date, then undated by id, as the client returns them.
		VikunjaTask[] tasks =
		[
			new(1, "Overdue low", false, lastWeek, 1),
			new(2, "Overdue unset", false, yesterday, 0),
			new(3, "Tomorrow medium", false, tomorrow, 2),
			new(4, "Unset", false),
			new(5, "Do now", false, Priority: 5),
			new(6, "Medium", false, Priority: 2),
			new(7, "Urgent", false, Priority: 4),
		];

		var ordered = TaskLabels.ByPriority(tasks, today).Select(task => task.Id);

		Assert.That(ordered, Is.EqualTo(PriorityOrder));
	}

	private static readonly long[] PriorityOrder = [1, 2, 5, 7, 3, 6, 4];

	[Test]
	public void A_priority_widget_draws_rows_in_priority_order()
	{
		var store = new FakeVikunja().CreateStore(out _);
		store.Tasks.Value = [new VikunjaTask(1, "Plain", false), new VikunjaTask(2, "Urgent", false, Priority: 4)];

		var host = UiTestHost.Render(TasksView.Build(store, WidgetSettings.Default with { ByPriority = true }, onCheck: null));

		var description = host.Describe();
		Assert.That(description.IndexOf("Urgent", StringComparison.Ordinal), Is.LessThan(description.IndexOf("Plain", StringComparison.Ordinal)));
	}

	[TestCase("""{"order":"priority"}""", true)]
	[TestCase("""{"order":"due"}""", false)]
	[TestCase("""{"order":3}""", false)]
	[TestCase("""{}""", false)]
	public void Widgets_keep_the_due_date_order_unless_priority_is_chosen(string json, bool byPriority)
	{
		using var document = System.Text.Json.JsonDocument.Parse(json);

		Assert.That(WidgetSettings.Read(document.RootElement).ByPriority, Is.EqualTo(byPriority));
	}

	[Test]
	public void A_task_is_overdue_only_when_it_has_a_past_due_date()
	{
		var today = DateOnly.FromDateTime(DateTime.Now);
		Assert.That(TaskLabels.IsOverdue(new VikunjaTask(1, "a", false, DateTimeOffset.Now.AddDays(-2)), today), Is.True);
		Assert.That(TaskLabels.IsOverdue(new VikunjaTask(1, "a", false, DateTimeOffset.Now.AddDays(2)), today), Is.False);
		Assert.That(TaskLabels.IsOverdue(new VikunjaTask(1, "a", false, DateTimeOffset.MinValue), today), Is.False);
		Assert.That(TaskLabels.IsOverdue(new VikunjaTask(1, "a", false), today), Is.False);
	}

	[Test]
	public void The_counter_option_adds_a_square_layout_showing_the_open_count()
	{
		var counter = UiTestHost.Render(TasksView.Build(StoreWith("A", "B", "C"), WidgetSettings.Default with { SquareCounter = true }, onCheck: null));
		var list = UiTestHost.Render(TasksView.Build(StoreWith("A", "B", "C"), WidgetSettings.Default, onCheck: null));

		Assert.That(counter.Describe(), Does.Contain("Widgets.OpenTasks"));
		Assert.That(list.Describe(), Does.Not.Contain("Widgets.OpenTasks"));
	}

	private static string[] Titles(int count) => Enumerable.Range(1, count).Select(i => $"Task{i:00}").ToArray();

	[Test]
	public void Swiping_up_shows_the_next_page_and_down_goes_back_wrapping_around()
	{
		// A 1x1-shaped tile fits 5 rows, so 12 tasks make 3 pages.
		var host = UiTestHost.Render(TasksView.Build(StoreWith(Titles(12)), WidgetSettings.Default, onCheck: null));
		var pager = host.ByType("ui.stack").First(node => node.Id.EndsWith(".compact", StringComparison.Ordinal));

		Assert.That(host.ByText("Task01"), Is.Not.Empty);
		pager.Raise(UiComponentEvents.Swipe, "up");
		Assert.That(host.ByText("Task01"), Is.Empty);
		Assert.That(host.ByText("Task06"), Is.Not.Empty);

		pager.Raise(UiComponentEvents.Swipe, "down");
		pager.Raise(UiComponentEvents.Swipe, "down");
		Assert.That(host.ByText("Task11"), Is.Not.Empty);
	}

	[Test]
	public void A_page_past_the_end_is_pulled_back_when_tasks_are_completed()
	{
		var store = StoreWith(Titles(12));
		var host = UiTestHost.Render(TasksView.Build(store, WidgetSettings.Default, onCheck: null));
		var pager = host.ByType("ui.stack").First(node => node.Id.EndsWith(".compact", StringComparison.Ordinal));
		pager.Raise(UiComponentEvents.Swipe, "up");
		pager.Raise(UiComponentEvents.Swipe, "up");

		store.Tasks.Value = store.Tasks.Peek().Take(3).ToList();

		Assert.That(host.ByText("Task01"), Is.Not.Empty);
	}

	[TestCase(0, 5, 1)]
	[TestCase(5, 5, 1)]
	[TestCase(6, 5, 2)]
	[TestCase(50, 5, 10)]
	public void Pages_are_counted_from_the_tasks_and_rows_per_page(int total, int perPage, int pages)
	{
		Assert.That(TasksView.PageCount(total, perPage), Is.EqualTo(pages));
		Assert.That(TasksView.CurrentPage(99, total, perPage), Is.EqualTo(pages - 1));
	}

	[Test]
	public void A_new_day_draws_the_rows_again_so_date_labels_are_not_stale()
	{
		var store = StoreWith("Pay bill");
		var host = UiTestHost.Render(TasksView.Build(store, WidgetSettings.Default, onCheck: null));
		var before = host.Describe();

		store.Today.Value = store.Today.Peek().AddDays(1);

		Assert.That(host.Describe(), Is.Not.EqualTo(before));
	}

	[TestCase(StoreStatus.Unavailable)]
	[TestCase(StoreStatus.Unauthorized)]
	[TestCase(StoreStatus.Outdated)]
	public void Old_tasks_still_on_screen_are_dimmed_and_marked_when_they_could_not_be_refreshed(StoreStatus status)
	{
		var store = StoreWith("Buy milk");
		var host = UiTestHost.Render(TasksView.Build(store, WidgetSettings.Default, onCheck: null));
		var before = host.Describe();
		Assert.That(host.ByText("!"), Is.Empty);

		store.Status.Value = status;

		Assert.That(host.ByText("!"), Is.Not.Empty);
		Assert.That(host.Describe(), Is.Not.EqualTo(before));

		store.Status.Value = StoreStatus.Ready;
		Assert.That(host.ByText("!"), Is.Empty);
	}

	[Test]
	public void The_counter_tile_is_marked_too()
	{
		var store = StoreWith("A", "B");
		var host = UiTestHost.Render(TasksView.Build(store, WidgetSettings.Default with { SquareCounter = true }, onCheck: null));

		store.Status.Value = StoreStatus.Unavailable;

		Assert.That(host.ByText("!"), Is.Not.Empty);
	}

	[Test]
	public void Due_dates_are_worded_as_overdue_today_or_tomorrow_and_undated_tasks_get_no_label()
	{
		var now = DateTimeOffset.Now;
		var store = new FakeVikunja().CreateStore(out _);
		store.Tasks.Value =
		[
			new VikunjaTask(1, "Late", false, now.AddDays(-3)),
			new VikunjaTask(2, "Now", false, now),
			new VikunjaTask(3, "Soon", false, now.AddDays(1)),
			new VikunjaTask(4, "Whenever", false),
		];

		var description = UiTestHost.Render(TasksView.Build(store, WidgetSettings.Default, onCheck: null)).Describe();

		Assert.That(description, Does.Contain("Widgets.Due.Overdue"));
		Assert.That(description, Does.Contain("Widgets.Due.Today"));
		Assert.That(description, Does.Contain("Widgets.Due.Tomorrow"));
		Assert.That(description.Split("Widgets.Due.").Length - 1, Is.EqualTo(3));
	}
}
