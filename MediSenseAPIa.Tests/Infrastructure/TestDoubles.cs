using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using MediSenseAPIa.Services.Ai;

namespace MediSenseAPIa.Tests.Infrastructure;

// خدمة AI وهمية: الاختبار بيحدد الخطورة والتنبيه اللي هيرجعوا، أو يخلّيها "واقعة"
public class TestAiService : IAiService
{
    private readonly FakeAiService _fake = new();

    public RiskLevel NextSkinRisk { get; set; } = RiskLevel.Low;
    public RiskLevel NextVitalsRisk { get; set; } = RiskLevel.Low;
    public string? NextTrendAlert { get; set; }
    public bool IsDown { get; set; }

    public Task<SkinAnalysisResult> AnalyzeSkinAsync(Stream image, string fileName, string contentType, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        var result = new SkinAnalysisResult
        {
            Condition = "Eczema",
            ConditionAr = "إكزيما",
            Confidence = 0.78,
            RiskLevel = NextSkinRisk,
            Recommendation = "يُفضّل متابعة مع دكتور جلدية.",
            TopPredictions = new List<PredictionResult>
            {
                new("Eczema", "إكزيما", 0.78),
                new("Dermatitis", "التهاب جلد تلامسي", 0.15),
                new("Psoriasis", "صدفية", 0.07),
            },
        };
        return Task.FromResult(result with { RawJson = "{\"condition\":\"Eczema\",\"confidence\":0.78}" });
    }

    public Task<VitalsAssessmentResult> AssessVitalsAsync(VitalsAssessmentRequest request, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        var result = new VitalsAssessmentResult { Assessment = "test assessment", RiskLevel = NextVitalsRisk, TrendAlert = NextTrendAlert };
        return Task.FromResult(result with { RawJson = "{\"assessment\":\"test assessment\"}" });
    }

    public Task<AssistantReplyResult> ChatAsync(AssistantChatRequest request, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        return _fake.ChatAsync(request, cancellationToken);
    }

    public Task<AssistantReplyResult> ChatWithVoiceAsync(Stream audio, string fileName, string contentType, AssistantChatRequest request, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        return _fake.ChatWithVoiceAsync(audio, fileName, contentType, request, cancellationToken);
    }

    private void ThrowIfDown()
    {
        if (IsDown)
        {
            throw new AiServiceUnavailableException("The AI service is down for this test.");
        }
    }
}

// بدل ما الإيميل يتبعت، بيتحفظ هنا، والاختبار بياخد منه كود الـ OTP
public class TestEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<(string To, string Subject, string Body)> _sent = new();

    public Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken)
    {
        _sent.Enqueue((toEmail, subject, body));
        return Task.CompletedTask;
    }

    public string LatestCodeFor(string email) => CodeIn(_sent.Last(e => e.To == email).Body);

    public string LatestPasswordResetCodeFor(string email) =>
        CodeIn(_sent.Last(e => e.To == email && e.Subject.Contains("كلمة السر")).Body);

    private static string CodeIn(string body) => Regex.Match(body, @"\b\d{6}\b").Value;
}
