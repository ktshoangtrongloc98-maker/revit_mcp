using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RevitMCP.Addin.Core
{
    public sealed class JsonRpcRequest
    {
        [JsonProperty("jsonrpc")]
        public string JsonRpc { get; set; } = "2.0";

        [JsonProperty("id")]
        public JToken? Id { get; set; }

        [JsonProperty("method")]
        public string Method { get; set; } = string.Empty;

        [JsonProperty("params")]
        public JObject? Params { get; set; }

        [JsonProperty("authToken", NullValueHandling = NullValueHandling.Ignore)]
        public string? AuthToken { get; set; }
    }

    public sealed class JsonRpcResponse
    {
        [JsonProperty("jsonrpc")]
        public string JsonRpc { get; set; } = "2.0";

        [JsonProperty("id")]
        public JToken? Id { get; set; }

        [JsonProperty("result", NullValueHandling = NullValueHandling.Ignore)]
        public object? Result { get; set; }

        [JsonProperty("error", NullValueHandling = NullValueHandling.Ignore)]
        public JsonRpcError? Error { get; set; }

        public static JsonRpcResponse Success(JToken? id, object? result) => new JsonRpcResponse
        {
            Id = id,
            Result = result ?? new { ok = true }
        };

        public static JsonRpcResponse Failure(JToken? id, int code, string message, object? data = null) => new JsonRpcResponse
        {
            Id = id,
            Error = new JsonRpcError { Code = code, Message = message, Data = data }
        };
    }

    public sealed class JsonRpcError
    {
        [JsonProperty("code")]
        public int Code { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; } = string.Empty;

        [JsonProperty("data", NullValueHandling = NullValueHandling.Ignore)]
        public object? Data { get; set; }
    }

    public static class JsonRpcErrorCodes
    {
        public const int ParseError = -32700;
        public const int InvalidRequest = -32600;
        public const int MethodNotFound = -32601;
        public const int InvalidParams = -32602;
        public const int InternalError = -32603;

        public const int NoActiveDocument = -32001;
        public const int Unauthorized = -32002;
        public const int PermissionDenied = -32003;
        public const int RevitApiError = -32004;
        public const int TimeoutError = -32005;
    }
}
