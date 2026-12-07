using MacroDeck.Localization;

namespace VikunjaPlugin.Api;

public enum VikunjaFailure
{
	NotConfigured,
	Unauthorized,
	Unreachable,
	Timeout,
	Rejected,
	NotVikunja,
	Outdated,
	Forbidden,
	SourceGone,
}

public sealed class VikunjaException(VikunjaFailure reason, Exception? inner = null)
	: Exception($"Vikunja request failed: {reason}.", inner)
{
	public VikunjaFailure Reason { get; } = reason;

	public LocalizedText UserMessage => Reason switch
	{
		VikunjaFailure.NotConfigured => Strings.Errors.NotConfigured(),
		VikunjaFailure.Unauthorized => Strings.Errors.Unauthorized(),
		VikunjaFailure.Unreachable => Strings.Errors.Unreachable(),
		VikunjaFailure.Timeout => Strings.Errors.Timeout(),
		VikunjaFailure.NotVikunja => Strings.Errors.NotVikunja(),
		VikunjaFailure.Outdated => Strings.Errors.Outdated(VikunjaClient.MinimumVersion.ToString()),
		VikunjaFailure.Forbidden => Strings.Errors.Forbidden(),
		VikunjaFailure.SourceGone => Strings.Errors.SourceGone(),
		_ => Strings.Errors.Rejected(),
	};
}
