using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.Bridge
{
    /// <summary>
    /// Localhost TCP server (NDJSON / JSON-RPC 2.0) running on background threads.
    /// Bridges any external MCP server (TypeScript/Python/etc.) into Autodesk Revit.
    /// </summary>
    public sealed class TcpBridgeServer : IDisposable
    {
        private readonly RevitEventDispatcher _dispatcher;
        private readonly CommandRouter _router;
        private readonly BridgeSettings _settings;

        private TcpListener? _listener;
        private CancellationTokenSource? _cts;
        private int _activeClients;
        private long _totalRequests;

        public bool IsRunning { get; private set; }
        public int ActiveClients => _activeClients;
        public long TotalRequests => Interlocked.Read(ref _totalRequests);
        public string Endpoint => $"{_settings.Host}:{_settings.Port}";

        public event Action? StateChanged;

        public TcpBridgeServer(
            RevitEventDispatcher dispatcher,
            CommandRouter router,
            BridgeSettings settings)
        {
            _dispatcher = dispatcher;
            _router = router;
            _settings = settings;
        }

        public void Start()
        {
            if (IsRunning) return;

            IPAddress ip = IPAddress.TryParse(_settings.Host, out IPAddress? parsed)
                ? parsed
                : IPAddress.Loopback;

            _cts = new CancellationTokenSource();
            _listener = new TcpListener(ip, _settings.Port);
            _listener.Start();
            IsRunning = true;

            BridgeLogger.Info($"Revit MCP Bridge started on tcp://{ip}:{_settings.Port}");
            StateChanged?.Invoke();

            _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
        }

        public void Stop()
        {
            if (!IsRunning) return;

            IsRunning = false;
            try { _cts?.Cancel(); } catch { }
            try { _listener?.Stop(); } catch { }
            _listener = null;
            _cts?.Dispose();
            _cts = null;

            BridgeLogger.Info("Revit MCP Bridge stopped.");
            StateChanged?.Invoke();
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener != null)
            {
                try
                {
                    TcpClient client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    _ = Task.Run(() => HandleClientAsync(client, ct), ct);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (!ct.IsCancellationRequested)
                        BridgeLogger.Error($"AcceptLoop error: {ex.Message}");
                }
            }
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
        {
            Interlocked.Increment(ref _activeClients);
            StateChanged?.Invoke();

            string remote = client.Client.RemoteEndPoint?.ToString() ?? "local";
            BridgeLogger.Info($"MCP client connected ({remote}).");

            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                using (var reader = new StreamReader(stream, new UTF8Encoding(false), false, 65536, leaveOpen: true))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 65536, leaveOpen: true) { AutoFlush = true })
                {
                    while (!ct.IsCancellationRequested)
                    {
                        string? line = await reader.ReadLineAsync().ConfigureAwait(false);
                        if (line == null) break; // Client disconnected gracefully
                        if (string.IsNullOrWhiteSpace(line)) continue;

                        JsonRpcResponse response = await ProcessLineAsync(line, ct).ConfigureAwait(false);
                        string serialized = JsonConvert.SerializeObject(response, Formatting.None);
                        await writer.WriteLineAsync(serialized).ConfigureAwait(false);
                    }
                }
            }
            catch (IOException)
            {
                // Client disconnected abruptly
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                    BridgeLogger.Error($"Client session error ({remote}): {ex.Message}");
            }
            finally
            {
                Interlocked.Decrement(ref _activeClients);
                BridgeLogger.Info($"MCP client disconnected ({remote}).");
                StateChanged?.Invoke();
            }
        }

        private async Task<JsonRpcResponse> ProcessLineAsync(string line, CancellationToken ct)
        {
            JsonRpcRequest? request;
            try
            {
                request = JsonConvert.DeserializeObject<JsonRpcRequest>(line);
            }
            catch (Exception ex)
            {
                return JsonRpcResponse.Failure(null, JsonRpcErrorCodes.ParseError, $"Invalid JSON: {ex.Message}");
            }

            if (request == null || string.IsNullOrWhiteSpace(request.Method))
            {
                return JsonRpcResponse.Failure(request?.Id, JsonRpcErrorCodes.InvalidRequest, "JSON-RPC request must specify 'method'.");
            }

            // Optional shared token authentication
            if (!string.IsNullOrEmpty(_settings.AuthToken) &&
                !string.Equals(request.AuthToken, _settings.AuthToken, StringComparison.Ordinal))
            {
                BridgeLogger.Warn($"Rejected unauthorized request for method '{request.Method}'.");
                return JsonRpcResponse.Failure(request.Id, JsonRpcErrorCodes.Unauthorized, "Invalid or missing bridge auth token.");
            }

            Interlocked.Increment(ref _totalRequests);
            BridgeLogger.Info($"-> {request.Method}");
            StateChanged?.Invoke();

            try
            {
                int timeoutMs = request.Params?["timeoutMs"]?.Value<int>() ?? 60000;
                timeoutMs = Math.Max(5000, Math.Min(timeoutMs, 300000));

                object? result = await _dispatcher.ExecuteOnRevitThreadAsync(uiApp =>
                {
                    var ctx = new CommandContext(uiApp, _settings, request.Params);
                    return _router.Dispatch(request.Method, ctx);
                }, timeoutMs, ct).ConfigureAwait(false);

                return JsonRpcResponse.Success(request.Id, result);
            }
            catch (RevitCommandException rce)
            {
                BridgeLogger.Warn($"<- {request.Method} failed ({rce.ErrorCode}): {rce.Message}");
                return JsonRpcResponse.Failure(request.Id, rce.ErrorCode, rce.Message, rce.ErrorData);
            }
            catch (TimeoutException tex)
            {
                BridgeLogger.Error($"<- {request.Method} timeout: {tex.Message}");
                return JsonRpcResponse.Failure(request.Id, JsonRpcErrorCodes.TimeoutError, tex.Message);
            }
            catch (Exception ex)
            {
                BridgeLogger.Error($"<- {request.Method} exception: {ex.Message}");
                return JsonRpcResponse.Failure(
                    request.Id,
                    JsonRpcErrorCodes.RevitApiError,
                    ex.Message,
                    new { exceptionType = ex.GetType().Name });
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
