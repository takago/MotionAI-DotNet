using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;

namespace MotionAI.DotNet.LLM;

/// <summary>Only locally defined messages are safe to present. Never expose upstream exception text.</summary>
public sealed class LlmError : IOException
{
    public int? StatusCode { get; }
    public string Code { get; }
    LlmError(string code, string message, int? status = null) : base(message) { Code = code; StatusCode = status; }
    public static LlmError Http(int status, bool modelMissing = false) => new("http_" + status,
        status switch
        {
            400 when modelMissing => "モデル名が見つかりません（HTTP 400）",
            400 => "リクエストが不正です（HTTP 400）",
            401 => "認証エラー：APIキーを確認してください（HTTP 401）",
            403 => "アクセス権限エラー（HTTP 403）",
            404 when modelMissing => "モデル名が見つかりません（HTTP 404）",
            404 => "モデルまたは接続先が見つかりません（HTTP 404）",
            408 => "サーバのリクエストタイムアウト（HTTP 408）",
            429 => "リクエスト制限（HTTP 429）",
            502 => "バックエンド接続エラー（HTTP 502）",
            503 => "サービス利用不可（HTTP 503）",
            504 => "バックエンド応答タイムアウト（HTTP 504）",
            _ => "HTTPエラー（" + status + "）"
        }, status);
    public static LlmError Timeout() => new("timeout", "応答タイムアウト");
    public static string Describe(Exception error)
    {
        if (error is LlmError known) return known.Message;
        if (error is OperationCanceledException) return "中止しました";
        if (error is TimeoutException) return Timeout().Message;
        if (error is JsonException or FormatException) return "解析データの形式が不正です";
        for (Exception? e = error; e != null; e = e.InnerException)
        {
            if (e is AuthenticationException) return "TLS証明書またはTLS接続の検証に失敗しました";
            if (e is SocketException socket) return socket.SocketErrorCode switch
            {
                SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => "ホスト名を解決できません（DNS）",
                SocketError.ConnectionRefused => "サーバに接続できません（接続拒否）",
                SocketError.TimedOut => "接続タイムアウト",
                _ => "ネットワーク接続エラー"
            };
        }
        return error is HttpRequestException ? "HTTP接続エラー" : "解析処理に失敗しました";
    }
    internal static bool IsModelMissing(byte[] body)
    {
        try
        {
            using var json = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 8 });
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String && detail.GetString() == "Model not found or unpublished") return true;
            return root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String && code.GetString() == "model_not_found";
        }
        catch (JsonException) { return false; }
    }
}
