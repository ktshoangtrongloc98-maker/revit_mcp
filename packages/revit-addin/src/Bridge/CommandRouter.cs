using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.Bridge
{
    public sealed class RevitCommandException : Exception
    {
        public int ErrorCode { get; }
        public object? ErrorData { get; }

        public RevitCommandException(int errorCode, string message, object? data = null)
            : base(message)
        {
            ErrorCode = errorCode;
            ErrorData = data;
        }
    }

    public sealed class CommandContext
    {
        public UIApplication UiApp { get; }
        public UIDocument? UiDoc => UiApp.ActiveUIDocument;
        public Document? Doc => UiApp.ActiveUIDocument?.Document;
        public BridgeSettings Settings { get; }
        public JObject Params { get; }

        public CommandContext(UIApplication uiApp, BridgeSettings settings, JObject? parameters)
        {
            UiApp = uiApp;
            Settings = settings;
            Params = parameters ?? new JObject();
        }

        public Document RequireDocument()
        {
            Document? doc = Doc;
            if (doc == null)
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.NoActiveDocument,
                    "No active Revit document is open. Please open a project (.rvt) or family (.rfa) in Revit first.");
            }
            return doc;
        }

        public UIDocument RequireUiDocument()
        {
            UIDocument? uiDoc = UiDoc;
            if (uiDoc == null)
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.NoActiveDocument,
                    "No active Revit document is open.");
            }
            return uiDoc;
        }
    }

    /// <summary>
    /// Extensible handler interface for MCP commands inside Revit.
    /// HTL TOOL modules can implement this interface and register via CommandRouter.Register().
    /// </summary>
    public interface IRevitCommandHandler
    {
        string Method { get; }
        object? Execute(CommandContext ctx);
    }

    public sealed class DelegateCommandHandler : IRevitCommandHandler
    {
        private readonly Func<CommandContext, object?> _handler;
        public string Method { get; }

        public DelegateCommandHandler(string method, Func<CommandContext, object?> handler)
        {
            Method = method;
            _handler = handler;
        }

        public object? Execute(CommandContext ctx) => _handler(ctx);
    }

    /// <summary>
    /// Central registry mapping JSON-RPC method names to Revit command handlers.
    /// </summary>
    public sealed class CommandRouter
    {
        private readonly ConcurrentDictionary<string, IRevitCommandHandler> _handlers =
            new ConcurrentDictionary<string, IRevitCommandHandler>(StringComparer.OrdinalIgnoreCase);

        public void Register(IRevitCommandHandler handler)
        {
            _handlers[handler.Method] = handler;
        }

        public void Register(string method, Func<CommandContext, object?> handler)
        {
            _handlers[method] = new DelegateCommandHandler(method, handler);
        }

        public IReadOnlyList<string> GetRegisteredMethods() =>
            _handlers.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

        public bool TryGetHandler(string method, out IRevitCommandHandler? handler) =>
            _handlers.TryGetValue(method, out handler);

        public object? Dispatch(string method, CommandContext ctx)
        {
            if (!_handlers.TryGetValue(method, out IRevitCommandHandler? handler) || handler == null)
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.MethodNotFound,
                    $"Unknown Revit bridge method '{method}'. Available methods: {_handlers.Count}.");
            }

            return handler.Execute(ctx);
        }
    }
}
