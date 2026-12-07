using System.Globalization;
using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Config.Options;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;
using VikunjaPlugin.Api;

namespace VikunjaPlugin.Widgets;

internal static class TasksConfigView
{
	public static UiElement Build(JsonElement data, VikunjaClient client)
	{
		var source = new UiState<string>(TaskSource.Read(data).Value);
		var sourceHint = new UiState<LocalizedText>(Strings.Config.Source.Description());
		var sourceOptions = new UiOptionsState(UiOptionSource.From((_, cancellationToken)
			=> SourceOptionsAsync(client, source.Peek(), sourceHint, cancellationToken)));
		sourceOptions.Reload();

		var fontSize = new UiState<double>(WidgetSettings.ReadPercent(data, "fontSize"));
		var cardSize = new UiState<double>(WidgetSettings.ReadPercent(data, "cardSize"));
		var squareDisplay = new UiState<string>(WidgetSettings.ReadSquareDisplay(data));
		var order = new UiState<string>(WidgetSettings.ReadOrder(data));

		return new UiWidgetConfiguration
		{
			Key = "root",
			Properties = new UiWidgetProperties
			{
				Key = "properties",
				Children =
				[
					new UiDynamicChoiceInput
					{
						Key = TaskSource.Key,
						Label = Strings.Config.Source.Label(),
						Description = UiText.Optional(() => sourceHint.Value),
						Searchable = UiValue.Of(true),
						Binding = Bind.To(source),
						OptionsState = sourceOptions,
					},
					new UiChoiceInput
					{
						Key = WidgetSettings.OrderKey,
						Label = Strings.Config.Order.Label(),
						Description = Strings.Config.Order.Description(),
						Segmented = UiValue.Of(true),
						Options = UiValue.Of<IReadOnlyList<UiOption>>(
						[
							new UiOption { Value = WidgetSettings.DueValue, Label = Strings.Config.Order.DueDate() },
							new UiOption { Value = WidgetSettings.PriorityValue, Label = Strings.Config.Order.Priority() },
						]),
						Binding = Bind.To(order),
					},
					Percent("fontSize", Strings.Config.FontSize.Label(), Strings.Config.FontSize.Description(), fontSize),
					Percent("cardSize", Strings.Config.CardSize.Label(), Strings.Config.CardSize.Description(), cardSize),
					new UiChoiceInput
					{
						Key = "squareDisplay",
						Label = Strings.Config.SquareDisplay.Label(),
						Description = Strings.Config.SquareDisplay.Description(),
						Segmented = UiValue.Of(true),
						Options = UiValue.Of<IReadOnlyList<UiOption>>(
						[
							new UiOption { Value = WidgetSettings.ListValue, Label = Strings.Config.SquareDisplay.List() },
							new UiOption { Value = WidgetSettings.CounterValue, Label = Strings.Config.SquareDisplay.Counter() },
						]),
						Binding = Bind.To(squareDisplay),
					},
				],
			},
		};
	}

	/// <summary>Every open task first, then the projects as "Parent / Child", then the saved filters. Never fails: without the permission to list projects the hint says so and "All my tasks" stays usable.</summary>
	internal static async Task<IReadOnlyList<UiOption>> SourceOptionsAsync(
		VikunjaClient client,
		string current,
		UiState<LocalizedText> hint,
		CancellationToken cancellationToken)
	{
		var options = new List<UiOption> { new() { Value = TaskSource.AllValue, Label = Strings.Config.Source.All() } };
		try
		{
			options.AddRange(ProjectOptions(await client.GetProjectsAsync(cancellationToken)));
			hint.Value = Strings.Config.Source.Description();
		}
		catch (VikunjaException exception)
		{
			// A token without Projects: Read All gets 401, the same answer as a rejected token; the tiles already report the latter.
			hint.Value = exception.Reason == VikunjaFailure.Unauthorized ? Strings.Config.Source.NeedsPermission() : exception.UserMessage;
		}

		if (options.TrueForAll(option => option.Value != current) && TaskSource.Parse(current).ProjectId is { } missingId)
		{
			// A saved filter's pseudo project id is -filterId - 1; the user knows the filter by its own id.
			var label = missingId < -1
				? Strings.Config.Source.UnknownFilter((-missingId - 1).ToString(CultureInfo.InvariantCulture))
				: Strings.Config.Source.Unknown(current);
			options.Add(new UiOption { Value = current, Label = label });
		}

		return options;
	}

	internal static IEnumerable<UiOption> ProjectOptions(IReadOnlyList<VikunjaProject> projects)
	{
		var byId = projects.ToDictionary(project => project.Id);
		return projects
			.Select(project => (Project: project, Path: PathOf(project, byId)))
			.OrderBy(item => item.Project.IsSavedFilter)
			.ThenBy(item => item.Path, StringComparer.CurrentCultureIgnoreCase)
			.Select(item => new UiOption
			{
				Value = new TaskSource(item.Project.Id).Value,
				Label = item.Path,
				Badge = item.Project.IsSavedFilter ? Strings.Config.Source.FilterBadge() : default,
			});
	}

	private static string PathOf(VikunjaProject project, Dictionary<long, VikunjaProject> byId)
	{
		var titles = new List<string> { project.Title };
		var parentId = project.ParentProjectId;
		// The depth cap guards against a parent loop in bad data; real trees are a few levels deep.
		while (parentId is > 0 && byId.TryGetValue(parentId.Value, out var parent) && titles.Count < 16)
		{
			titles.Add(parent.Title);
			parentId = parent.ParentProjectId;
		}

		titles.Reverse();
		return string.Join(" / ", titles);
	}

	private static UiNumberInput Percent(string key, UiText label, UiText description, UiState<double> state) => new()
	{
		Key = key,
		Label = label,
		Description = description,
		Min = WidgetSettings.MinPercent,
		Max = WidgetSettings.MaxPercent,
		Step = 5,
		ShowSlider = true,
		Binding = Bind.To(state),
	};
}
