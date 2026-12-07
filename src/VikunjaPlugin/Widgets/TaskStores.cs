using Microsoft.Extensions.Hosting;
using Serilog;
using VikunjaPlugin.Api;

namespace VikunjaPlugin.Widgets;

/// <summary>
/// One <see cref="TaskStore"/> per source that an open widget shows, refreshed together once a minute, so two widgets on the
/// same project share one request. A store whose last widget closed is kept until the next poll, so a widget that comes
/// straight back (a page switch) keeps its list instead of loading again.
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
		List<TaskStore> stores;
		lock (_lock)
		{
			stores = _entries.Values.Select(entry => entry.Store).ToList();
		}

		foreach (var store in stores)
		{
			store.Reset();
		}

		_wake.Release();
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		while (!stoppingToken.IsCancellationRequested)
		{
			Prune();
			await Task.WhenAll(Snapshot().Select(store => store.RefreshAsync(stoppingToken)));
			await _wake.WaitAsync(_pollInterval, stoppingToken);
			// Wakes asked for while refreshing are served by the next round, not by one extra round each.
			while (_wake.Wait(0, CancellationToken.None))
			{
			}
		}
	}

	/// <summary>The stores at least one open widget shows.</summary>
	internal IReadOnlyList<TaskStore> Snapshot()
	{
		lock (_lock)
		{
			return _entries.Values.Where(entry => entry.Users > 0).Select(entry => entry.Store).ToList();
		}
	}

	/// <summary>Forgets the sources no widget has shown since the last poll.</summary>
	internal void Prune()
	{
		lock (_lock)
		{
			foreach (var source in _entries.Where(pair => pair.Value.Users == 0).Select(pair => pair.Key).ToList())
			{
				_entries.Remove(source);
			}
		}
	}

	private void ForgetElsewhere(TaskStore origin, long taskId)
	{
		List<TaskStore> stores;
		lock (_lock)
		{
			// Includes stores kept after their last widget closed, so a widget that comes back does not show the task again.
			stores = _entries.Values.Select(entry => entry.Store).ToList();
		}

		foreach (var store in stores)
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
			if (_entries.TryGetValue(source, out var entry) && entry.Users > 0)
			{
				entry.Users--;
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
