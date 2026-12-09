using Codeer.LowCode.Blazor.Extras.Server.AI;
using System.Text;
using System.Text.Json;

namespace LowCodeApp.Server.Extras
{
    /// <summary>
    /// AITextAnalyzerField のファイルの取込で、Azure Document Intelligence (AISettings の DocumentAnalysisEndPoint) を設定していないときに使う文字起こし。
    /// Azure OpenAI (Responses API の input_image / input_file) で画像・PDF の文字と表を Markdown に書き起こす。
    /// 追加の Azure のリソースは要らない (AISettings の Azure OpenAI だけ)。呼び分けは <see cref="VisionOcrTextAnalyzeApi"/>。
    /// </summary>
    public static class OpenAIVisionOcr
    {
        static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(180) };

        /// <summary>Azure OpenAI の設定 (エンドポイント / キー / モデル) が揃っていて、この OCR が使えるか。</summary>
        public static bool IsAvailable(AISettings settings)
            => !string.IsNullOrWhiteSpace(settings.OpenAIEndPoint) && !string.IsNullOrWhiteSpace(settings.OpenAIKey) && !string.IsNullOrWhiteSpace(settings.ChatModel);

        /// <summary>対応するファイル種別か (画像と PDF)。</summary>
        public static bool IsSupported(string? fileName)
            => GetMediaType(fileName) != null;

        static string? GetMediaType(string? fileName) => Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".pdf" => "application/pdf",
            _ => null,
        };

        /// <summary>ファイルの内容を読み取り、文字と表を Markdown で返す。</summary>
        public static async Task<string> ReadAsync(AISettings settings, string? fileName, byte[] bytes, CancellationToken cancellationToken)
        {
            var mediaType = GetMediaType(fileName) ?? throw new NotSupportedException($"AI OCR が対応していないファイル形式です: {fileName} (画像 png/jpg/gif/webp か PDF)");
            var dataUrl = $"data:{mediaType};base64,{Convert.ToBase64String(bytes)}";
            object fileContent = mediaType == "application/pdf"
                ? new { type = "input_file", filename = Path.GetFileName(fileName ?? "document.pdf"), file_data = dataUrl }
                : new { type = "input_image", image_url = dataUrl, detail = "high" };

            const string instruction =
                "この文書は業務帳票 (請求書・納品書・注文書など) です。OCR として、書かれている文字をすべて読み取り、Markdown で書き起こしてください。\n" +
                "- 見出しと値の対応が分かるように「ラベル: 値」の形で書く (例: 請求書番号: XX-123)\n" +
                "- 表は Markdown の表にして、行と列 (品名・数量・単位・単価・金額 など) をそのまま保つ\n" +
                "- 金額・日付・番号・会社名は原文のまま写す。読めない箇所は [不明] と書き、推測で補完しない\n" +
                "- 説明や要約は付けず、書き起こしだけを出力する";

            var url = $"{settings.OpenAIEndPoint.TrimEnd('/')}/openai/v1/responses";
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("api-key", settings.OpenAIKey);
            request.Content = System.Net.Http.Json.JsonContent.Create(new
            {
                model = settings.ChatModel,
                input = new object[]
                {
                    new
                    {
                        role = "user",
                        content = new object[] { new { type = "input_text", text = instruction }, fileContent },
                    },
                },
            });
            using var response = await _http.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Azure OpenAI vision OCR failed (HTTP {(int)response.StatusCode}).");

            //Responses API: output[] の message の content[] (type = output_text) を連結する
            using var doc = JsonDocument.Parse(json);
            var sb = new StringBuilder();
            if (doc.RootElement.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in output.EnumerateArray())
                {
                    if (!item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) continue;
                    foreach (var c in content.EnumerateArray())
                    {
                        if (c.TryGetProperty("type", out var type) && type.GetString() == "output_text" && c.TryGetProperty("text", out var text))
                            sb.AppendLine(text.GetString());
                    }
                }
            }
            var result = sb.ToString().Trim();
            if (result.Length == 0) throw new InvalidOperationException("Azure OpenAI vision OCR returned no text.");
            return result;
        }
    }
}
