using System.Text.Json.Serialization;

namespace VikunjaPlugin.Api;

public sealed record VikunjaProject(
	long Id,
	string Title,
	[property: JsonPropertyName("parent_project_id")] long? ParentProjectId = null)
{
	/// <summary>Vikunja lists each saved filter as a project with the id -filterId - 1, so every id below -1 is a filter.</summary>
	public bool IsSavedFilter => Id < -1;
}
