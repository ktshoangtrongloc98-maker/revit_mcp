using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Autodesk.Revit.UI;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.Bridge
{
    /// <summary>
    /// Marshals arbitrary work from background network threads onto Autodesk Revit's
    /// single-threaded UI loop using ExternalEvent + ConcurrentQueue.
    /// </summary>
    public sealed class RevitEventDispatcher : IExternalEventHandler
    {
        private sealed class WorkItem
        {
            public Func<UIApplication, object?> Action { get; }
            public TaskCompletionSource<object?> Completion { get; }

            public WorkItem(Func<UIApplication, object?> action)
            {
                Action = action;
                Completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        private readonly ConcurrentQueue<WorkItem> _queue = new ConcurrentQueue<WorkItem>();
        private ExternalEvent? _externalEvent;
        private readonly object _initLock = new object();

        /// <summary>
        /// Must be called from Revit's main UI thread (e.g., OnStartup or an IExternalCommand).
        /// </summary>
        public void Initialize()
        {
            lock (_initLock)
            {
                if (_externalEvent == null)
                {
                    _externalEvent = ExternalEvent.Create(this);
                }
            }
        }

        public async Task<object?> ExecuteOnRevitThreadAsync(
            Func<UIApplication, object?> action,
            int timeoutMs = 60000,
            CancellationToken cancellationToken = default)
        {
            ExternalEvent? evt = _externalEvent;
            if (evt == null)
            {
                throw new InvalidOperationException("RevitEventDispatcher has not been initialized on the Revit UI thread.");
            }

            var item = new WorkItem(action);
            _queue.Enqueue(item);

            ExternalEventRequest status = evt.Raise();
            if (status == ExternalEventRequest.Denied || status == ExternalEventRequest.TimedOut)
            {
                BridgeLogger.Warn($"ExternalEvent.Raise returned {status}; request queued and waiting for Revit idle.");
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeoutMs);

            var delayTask = Task.Delay(Timeout.Infinite, cts.Token);
            var completed = await Task.WhenAny(item.Completion.Task, delayTask).ConfigureAwait(false);

            if (completed != item.Completion.Task)
            {
                throw new TimeoutException(
                    $"Revit did not process the command within {timeoutMs / 1000.0:0.#}s. " +
                    "Ensure no modal dialog is blocking Revit's UI.");
            }

            return await item.Completion.Task.ConfigureAwait(false);
        }

        public void Execute(UIApplication app)
        {
            while (_queue.TryDequeue(out WorkItem? item))
            {
                try
                {
                    object? result = item.Action(app);
                    item.Completion.TrySetResult(result);
                }
                catch (Exception ex)
                {
                    item.Completion.TrySetException(ex);
                }
            }
        }

        public string GetName() => "HTL TOOL - Revit MCP Bridge Dispatcher";
    }
}
