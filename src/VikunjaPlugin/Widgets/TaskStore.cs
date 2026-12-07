using MacroDeck.Sdk.Logging;
using MacroDeck.Ui.Runtime;
using Serilog;
using VikunjaPlugin.Api;

namespace VikunjaPlugin.Widgets;

/// <summary>
/// The open tasks of one source (every project, or one project or saved filter) that the widgets showing it draw from.
/// <see cref="TaskStores"/> refreshes it on a timer, so tiles never call the API themselves.
/// </summary>
#pragma warning disable CA1001 // A SemaphoreSlim whose AvailableWaitHandle is never read holds no unmanaged resource, and disposing it while a dropped source still refreshes would throw.
public sealed class TaskStore(VikunjaClient client, ILogger logger, long? projectId = null)
#pragma warning restore CA1001
{
	internal const int MaxTasks = 200;

	private readonly ILogger _logger = logger.ForContext<TaskStore>();
	private readonly FailureEpisodeTracker _failures = new();
	private readonly SemaphoreSlim _gate = new(1, 1);

	/// <summary>Raised with the id of a task this store marked done, so other sources showing it can drop it too.</summary>
	internal event Action<long>? TaskCompleted;

	public UiState<IReadOnlyList<VikunjaTask>> Tasks { get; } = new([]);

	public UiState<StoreStatus> Status { get; } = new(StoreStatus.Loading);

	/// <summary>The local date, moved on by each refresh, so rows that say "Today" or "Overdue" are redrawn when the day changes.</summary>
	public UiState<DateOnly> Today { get; } = new(DateOnly.FromDateTime(DateTime.Now));

	/// <summary>Drops what belongs to the previous credentials; the owner schedules the next refresh.</summary>
	public void Reset()
	{
		Tasks.Value = [];
		Status.Value = StoreStatus.Loading;
	}

	/// <summary>Removes a task another source just marked done.</summary>
	// shortcut: not taken under the gate, so a refresh of this store already in flight can show it until the next poll.
	internal void Forget(long taskId)
	{
		var tasks = Tasks.Peek();
		if (tasks.Any(task => task.Id == taskId))
		{
			Tasks.Value = tasks.Where(task => task.Id != taskId).ToList();
		}
	}

	public async Task RefreshAsync(CancellationToken cancellationToken)
	{
		// Serialized with CompleteAsync so a refresh that started before a press cannot bring the task back.
		await _gate.WaitAsync(cancellationToken);
		try
		{
			await RefreshCoreAsync(cancellationToken);
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task CompleteAsync(long taskId, CancellationToken cancellationToken)
	{
		await _gate.WaitAsync(cancellationToken);
		try
		{
			if (await client.CompleteTaskAsync(taskId, cancellationToken))
			{
				Tasks.Value = Tasks.Peek().Where(task => task.Id != taskId).ToList();
				TaskCompleted?.Invoke(taskId);
				return;
			}

			await RefreshCoreAsync(cancellationToken);
		}
		finally
		{
			_gate.Release();
		}
	}


	private async Task RefreshCoreAsync(CancellationToken cancellationToken)
	{
		Today.Value = DateOnly.FromDateTime(DateTime.Now);
		try
		{
			var tasks = await client.GetOpenTasksAsync(projectId, MaxTasks, cancellationToken);
			// An unchanged list is not written back, so tiles are not patched every minute for nothing.
			if (!tasks.SequenceEqual(Tasks.Peek()))
			{
				Tasks.Value = tasks;
			}

			Status.Value = StoreStatus.Ready;
			if (_failures.RecordSuccess() is { } ended)
			{
				_logger.Information("Vikunja is reachable again after {Failures} failed refreshes.", ended.Failures);
			}
		}
		catch (VikunjaException exception) when (exception.Reason == VikunjaFailure.NotConfigured)
		{
			Tasks.Value = [];
			Status.Value = StoreStatus.NotConfigured;
		}
		catch (VikunjaException exception) when (exception.Reason == VikunjaFailure.SourceGone)
		{
			// Tasks of a deleted or unshared project would only mislead, so they are not kept as stale.
			Tasks.Value = [];
			Status.Value = StoreStatus.SourceGone;
		}
		catch (VikunjaException exception)
		{
			// Stale tasks stay on screen so a failed refresh never looks like an empty list; the status marks them as old.
			Status.Value = exception.Reason switch
			{
				VikunjaFailure.Unauthorized => StoreStatus.Unauthorized,
				VikunjaFailure.Outdated => StoreStatus.Outdated,
				_ => StoreStatus.Unavailable,
			};
			var signal = _failures.RecordFailure(exception.Reason.ToString());
			if (signal.Kind != FailureEpisodeSignalKind.Quiet)
			{
				_logger.Warning(exception, "Refreshing Vikunja tasks failed ({Count} in a row).", signal.ConsecutiveFailures);
			}
		}
	}
}
