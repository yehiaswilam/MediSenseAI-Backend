using System.Net;
using System.Text;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services.Ai;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediSenseAPIa.Tests;

// بيتأكد إن HttpAiService بيبعت ويقرا الـ JSON بالشكل المتفق عليه مع خدمة Python (snake_case).
// أول ما خدمة Python تجهز، حط ردود حقيقية منها هنا بدل الأمثلة دي
public class AiContractTests
{
    [Fact]
    public async Task Skin_response_from_python_is_read_correctly()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"condition":"Melanoma","confidence":0.93,"risk_level":"high","gradcam_image_base64":"aGVsbG8=","top_predictions":[{"label":"Melanoma","score":0.93}]}""");
        var ai = CreateService(handler);

        var result = await ai.AnalyzeSkinAsync(new MemoryStream(new byte[] { 1 }), "scan.png", "image/png", CancellationToken.None);

        Assert.Equal("skin/analyze", handler.LastPath);
        Assert.Equal("Melanoma", result.Condition);
        Assert.Equal(0.93, result.Confidence);
        Assert.Equal(RiskLevel.High, result.RiskLevel);
        Assert.Equal("aGVsbG8=", result.GradcamImageBase64);
        Assert.Contains("top_predictions", result.RawJson);
    }

    [Fact]
    public async Task Vitals_request_is_sent_in_snake_case()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"assessment":"Normal","risk_level":"low","is_unusual_for_patient":true}""");
        var ai = CreateService(handler);
        var reading = new VitalValues(72, 120, 80, 95.5, 36.8, 98, new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc));

        var result = await ai.AssessVitalsAsync(new VitalsAssessmentRequest(reading, [], new PatientContext(40, "Male", ["ضغط"])), CancellationToken.None);

        Assert.Equal("vitals/assess", handler.LastPath);
        Assert.Contains("\"heart_rate\":72", handler.LastBody);
        Assert.Contains("\"oxygen_saturation\":98", handler.LastBody);
        Assert.Contains("\"chronic_conditions\":[", handler.LastBody);
        Assert.True(result.IsUnusualForPatient);
        Assert.Equal(RiskLevel.Low, result.RiskLevel);
        Assert.Null(result.TrendAlert);
    }

    [Fact]
    public async Task Skin_response_with_predictions_arabic_names_and_recommendation_is_read()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"condition":"Eczema","condition_ar":"إكزيما","confidence":0.78,"risk_level":"medium","recommendation":"يُفضّل متابعة مع دكتور جلدية","top_predictions":[{"label":"Eczema","label_ar":"إكزيما","confidence":0.78},{"label":"Dermatitis","label_ar":"التهاب جلد تلامسي","confidence":0.15}]}""");
        var ai = CreateService(handler);

        var result = await ai.AnalyzeSkinAsync(new MemoryStream(new byte[] { 1 }), "scan.png", "image/png", CancellationToken.None);

        Assert.Equal("إكزيما", result.ConditionAr);
        Assert.Equal("يُفضّل متابعة مع دكتور جلدية", result.Recommendation);
        Assert.Equal(2, result.TopPredictions.Count);
        Assert.Equal(new PredictionResult("Dermatitis", "التهاب جلد تلامسي", 0.15), result.TopPredictions[1]);
    }

    [Fact]
    public async Task Vitals_trend_alert_and_voice_symptoms_are_read()
    {
        var vitals = CreateService(new StubHandler(HttpStatusCode.OK,
            """{"assessment":"x","risk_level":"medium","is_unusual_for_patient":false,"trend_alert":"نسبة الأكسجين بتقل في آخر 6 قراءات"}"""));
        var voice = CreateService(new StubHandler(HttpStatusCode.OK,
            """{"transcript":"عندي صداع","reply":"ok","is_final":true,"risk_level":"medium","symptoms":["صداع","سخونية"],"advice":"ارتاح","report":"r"}"""));
        var reading = new VitalValues(null, null, null, null, null, 92, DateTime.UtcNow);

        var trend = await vitals.AssessVitalsAsync(new VitalsAssessmentRequest(reading, [], new PatientContext(null, null, [])), CancellationToken.None);
        var reply = await voice.ChatWithVoiceAsync(new MemoryStream(new byte[] { 1 }), "v.webm", "audio/webm",
            new AssistantChatRequest([], new PatientContext(null, null, [])), CancellationToken.None);

        Assert.Equal("نسبة الأكسجين بتقل في آخر 6 قراءات", trend.TrendAlert);
        Assert.Equal(new[] { "صداع", "سخونية" }, reply.Symptoms);
        Assert.Equal("ارتاح", reply.Advice);
        Assert.Equal("عندي صداع", reply.Transcript);
    }

    [Fact]
    public async Task Chat_response_with_final_report_is_read_correctly()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"reply":"Please see a doctor.","is_final":true,"risk_level":"emergency","report":"Chest pain"}""");
        var ai = CreateService(handler);

        var result = await ai.ChatAsync(new AssistantChatRequest([new ChatMessage("patient", "chest pain")], new PatientContext(null, null, [])), CancellationToken.None);

        Assert.Contains("\"role\":\"patient\"", handler.LastBody);
        Assert.True(result.IsFinal);
        Assert.Equal(RiskLevel.Emergency, result.RiskLevel);
        Assert.Equal("Chest pain", result.Report);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "this is not json")]
    public async Task Errors_or_bad_responses_become_ai_unavailable(HttpStatusCode status, string body)
    {
        var ai = CreateService(new StubHandler(status, body));

        await Assert.ThrowsAsync<AiServiceUnavailableException>(() =>
            ai.AnalyzeSkinAsync(new MemoryStream(new byte[] { 1 }), "scan.png", "image/png", CancellationToken.None));
    }

    [Fact]
    public async Task Unreachable_service_becomes_ai_unavailable()
    {
        var ai = CreateService(new StubHandler(new HttpRequestException("Connection refused")));

        await Assert.ThrowsAsync<AiServiceUnavailableException>(() =>
            ai.ChatAsync(new AssistantChatRequest([], new PatientContext(null, null, [])), CancellationToken.None));
    }

    private static HttpAiService CreateService(StubHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://ai.test/") };
        return new HttpAiService(http, NullLogger<HttpAiService>.Instance);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body = string.Empty;
        private readonly Exception? _error;

        public StubHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public StubHandler(Exception error)
        {
            _error = error;
        }

        public string LastPath { get; private set; } = string.Empty;
        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastPath = request.RequestUri!.AbsolutePath.TrimStart('/');
            LastBody = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);

            if (_error != null)
            {
                throw _error;
            }

            return new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") };
        }
    }
}
