using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MediSenseAPIa.Services.Ai
{
    // بيكلّم خدمة Python الحقيقية بـ HttpClient و JSON
    public class HttpAiService : IAiService
    {
        public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
        };

        private readonly HttpClient _http;
        private readonly ILogger<HttpAiService> _logger;

        public HttpAiService(HttpClient http, ILogger<HttpAiService> logger)
        {
            _http = http;
            _logger = logger;
        }

        public Task<SkinAnalysisResult> AnalyzeSkinAsync(Stream image, string fileName, string contentType, CancellationToken cancellationToken)
        {
            return SendAsync<SkinAnalysisResult>("skin/analyze", () =>
            {
                var form = new MultipartFormDataContent();
                form.Add(FileContent(image, contentType), "image", fileName);
                return form;
            }, (result, raw) => result with { RawJson = raw }, cancellationToken);
        }

        public Task<VitalsAssessmentResult> AssessVitalsAsync(VitalsAssessmentRequest request, CancellationToken cancellationToken)
        {
            return SendAsync<VitalsAssessmentResult>("vitals/assess", () => JsonContent(request),
                (result, raw) => result with { RawJson = raw }, cancellationToken);
        }

        public Task<AssistantReplyResult> ChatAsync(AssistantChatRequest request, CancellationToken cancellationToken)
        {
            return SendAsync<AssistantReplyResult>("assistant/chat", () => JsonContent(request),
                (result, raw) => result with { RawJson = raw }, cancellationToken);
        }

        public Task<AssistantReplyResult> ChatWithVoiceAsync(Stream audio, string fileName, string contentType, AssistantChatRequest request, CancellationToken cancellationToken)
        {
            return SendAsync<AssistantReplyResult>("assistant/voice", () =>
            {
                var form = new MultipartFormDataContent();
                form.Add(FileContent(audio, contentType), "audio", fileName);
                form.Add(new StringContent(JsonSerializer.Serialize(request, JsonOptions)), "context");
                return form;
            }, (result, raw) => result with { RawJson = raw }, cancellationToken);
        }

        // أي مشكلة في الكلام مع الخدمة (واقعة، اتأخرت، ردّت بخطأ، أو رد مش مفهوم)
        // بتتحوّل لـ AiServiceUnavailableException، واللي بيحوّلها لـ 503
        private async Task<T> SendAsync<T>(string path, Func<HttpContent> createContent, Func<T, string, T> attachRaw, CancellationToken cancellationToken)
        {
            try
            {
                using var content = createContent();
                using var response = await _http.PostAsync(path, content, cancellationToken);
                var raw = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("AI service returned {StatusCode} for {Path}: {Body}", (int)response.StatusCode, path, raw);
                    throw new AiServiceUnavailableException($"AI service returned {(int)response.StatusCode}.");
                }

                var result = JsonSerializer.Deserialize<T>(raw, JsonOptions)
                             ?? throw new JsonException("Empty response.");
                return attachRaw(result, raw);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                _logger.LogError(ex, "Calling the AI service at {Path} failed", path);
                throw new AiServiceUnavailableException("The AI service could not be reached.", ex);
            }
        }

        private static StreamContent FileContent(Stream stream, string contentType)
        {
            var content = new StreamContent(stream);
            content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            return content;
        }

        private static StringContent JsonContent<T>(T value)
        {
            return new StringContent(JsonSerializer.Serialize(value, JsonOptions), System.Text.Encoding.UTF8, "application/json");
        }
    }
}
