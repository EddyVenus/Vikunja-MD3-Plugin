using Microsoft.Extensions.Hosting;
using Serilog;
using VikunjaPlugin.Api;

namespace VikunjaPlugin.Widgets;

/// <summary>
/// One <see cref="TaskStore"/> per source that an open widget shows, refreshed together once a minute, so two widgets on the
/// same project share one request. A store lives while at least one widget holds a lease on it.
/// </summary>
public sealed class TaskStores(VikunjaClient client, ILogger logger) : BackgroundService
{
	private static readonly TimeSpan _pollInterval = TimeSpan.FromMinutes(1);

	private readonly Lock _lock = new();
	private readonly Dictionary<TaskSource, Entry> _entries = [];
	private readonly SemaphoreSlim _wake = new(0);

	/// <summary>Gives the store for a source, creating it and asking for an immediate refresh when no widget showed it yet.</summary>
	internal Lease Acquire(TaskSource source)
	{
		lock (_lock)
		{
			if (!_entries.TryGetValue(source, out var entry))
			{
				var store = new TaskStore(client, logger, source.ProjectId);
				store.TaskCompleted += taskId => ForgetElsewhere(store, taskId);
				entry = new Entry(store);
				_entries[source] = entry;
				_wake.Release();
			}

			entry.Users++;
			return new Lease(this, source, entry.Store);
		}
	}

	/// <summary>Drops every source's tasks after a configuration change and refreshes them all at once.</summary>
	public void Reset()
	{
		foreach (var store in Snapshot())
		{
			store.Reset();
		}

		_wake.Release();
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		while (!stoppingToken.IsCancellationRequested)
		{
			await Task.WhenAll(Snapshot().Select(store => store.RefreshAsync(stoppingToken)));
			await _wake.WaitAsync(_pollInterval, stoppingToken);
		}
	}

	internal IReadOnlyList<TaskStore> Snapshot()
	{
		lock (_lock)
		{
			return _entries.Values.Select(entry => entry.Store).ToList();
		}
	}

	private void ForgetElsewhere(TaskStore origin, long taskId)
	{
		foreach (var store in Snapshot())
		{
			if (store != origin)
			{
				store.Forget(taskId);
			}
		}
	}

	private void Release(TaskSource source)
	{
		lock (_lock)
		{
			if (_entries.TryGetValue(source, out var entry) && --entry.Users == 0)
			{
				_entries.Remove(source);
			}
		}
	}

	private sealed class Entry(TaskStore store)
	{
		public TaskStore Store { get; } = store;

		public int Users { get; set; }
	}

	/// <summary>A widget's hold on a store; disposing it lets the store go once no widget shows its source.</summary>
	internal sealed class Lease(TaskStores owner, TaskSource source, TaskStore store) : IDisposable
	{
		private int _disposed;

		public TaskStore Store { get; } = store;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _disposed, 1) == 0)
			{
				owner.Release(source);
			}
		}
	}
}
