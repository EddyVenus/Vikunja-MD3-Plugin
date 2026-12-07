using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Patches;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using VikunjaPlugin.Api;

namespace VikunjaPlugin.Widgets;

internal sealed class TasksSession : IUiSession
{
	private readonly UiView _view;

	/// <summary>Whether pressing a task completes it; false for read-only widgets and the editor preview.</summary>
	internal bool Checkable { get; }
	private readonly TaskStore _store;
	private readonly IDisposable? _lease;
	private IUiEventOrigin? _origin;

	/// <param name="lease">Released with the session, so a source no tile shows any more stops being polled.</param>
	public TasksSession(UiSurface surface, TaskStore store, WidgetSettings settings, bool checkable, IDisposable? lease = null)
	{
		_store = store;
		_lease = lease;
		Checkable = checkable;
		_view = new UiView(surface, TasksView.Build(store, settings, checkable ? CompleteAsync : null));
		_view.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
		_view.HandlerFaulted += (_, fault)
			=> Faulted?.Invoke(this, new UiSessionFaultedEventArgs(fault.Exception.Message, fault.Exception));
	}

	public event EventHandler? Changed;

	public event EventHandler<UiSessionFaultedEventArgs>? Faulted;

	public UiTree BuildTree() => _view.Tree;

	public IReadOnlyList<UiPatch> DrainPatches() => _view.DrainPatches();

	public void Dispatch(UiEvent uiEvent)
	{
		_origin = null;
		_view.Dispatch(uiEvent);
	}

	// Dispatch is never concurrent for one session, so a handler running inside it reads the right origin.
	public void Dispatch(UiEvent uiEvent, IUiEventOrigin origin)
	{
		_origin = origin;
		try
		{
			_view.Dispatch(uiEvent);
		}
		finally
		{
			_origin = null;
		}
	}

	public ValueTask DisposeAsync()
	{
		_view.Dispose();
		_lease?.Dispose();
		return ValueTask.CompletedTask;
	}

	private async Task CompleteAsync(VikunjaTask task, CancellationToken cancellationToken)
	{
		var origin = _origin;
		try
		{
			await _store.CompleteAsync(task.Id, cancellationToken);
		}
		catch (VikunjaException exception) when (origin is not null)
		{
			await origin.ReportFailureAsync(exception.UserMessage, cancellationToken);
		}
	}
}
