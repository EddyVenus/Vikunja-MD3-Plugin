using System.Globalization;
using System.Text.Json;

namespace VikunjaPlugin.Widgets;

/// <summary>What a widget lists: every open task, or those of one project or saved filter. Stored in the widget data as "source".</summary>
internal readonly record struct TaskSource(long? ProjectId)
{
	internal const string Key = "source";
	internal const string AllValue = "all";

	public static TaskSource All => default;

	/// <summary>The value stored in the widget data and used by the configuration picker.</summary>
	public string Value => ProjectId is { } id ? id.ToString(CultureInfo.InvariantCulture) : AllValue;

	/// <summary>Widgets saved before 2.1 have no source and keep listing every open task.</summary>
	public static TaskSource Read(JsonElement data)
		=> data.ValueKind == JsonValueKind.Object
			&& data.TryGetProperty(Key, out var value)
			&& value.ValueKind == JsonValueKind.String
				? Parse(value.GetString())
				: All;

	public static TaskSource Parse(string? value)
		=> long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id) && id != 0
			? new TaskSource(id)
			: All;
}
