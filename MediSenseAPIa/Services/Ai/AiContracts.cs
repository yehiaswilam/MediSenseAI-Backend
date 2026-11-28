using System.Text.Json.Serialization;
using MediSenseAPIa.Models;

namespace MediSenseAPIa.Services.Ai
{
    // الطريقة اللي الـ API بيكلّم بيها خدمة الـ AI (Python).
    // فيه نسختين: HttpAiService (الحقيقية) و FakeAiService (للتجربة لحد ما خدمة Python تجهز)
    public interface IAiService
    {
        Task<SkinAnalysisResult> AnalyzeSkinAsync(Stream image, string fileName, string contentType, CancellationToken cancellationToken);

        Task<VitalsAssessmentResult> AssessVitalsAsync(VitalsAssessmentRequest request, CancellationToken cancellationToken);

        Task<AssistantReplyResult> ChatAsync(AssistantChatRequest request, CancellationToken cancellationToken);

        Task<AssistantReplyResult> ChatWithVoiceAsync(Stream audio, string fileName, string contentType, AssistantChatRequest request, CancellationToken cancellationToken);
    }

    // لما خدمة الـ AI تقع أو ترد غلط. الـ API مش بيقع، بيرجّع 503 برسالة واضحة
    public class AiServiceUnavailableException : Exception
    {
        public AiServiceUnavailableException(string message, Exception? inner = null) : base(message, inner)
        {
        }
    }

    // ---------- شكل الـ JSON بين الـ API وخدمة Python ----------
    // أسماء الحقول بتتبعت snake_case (زي risk_level) لأن ده المعتاد في Python.
    // لازم الشكل ده يتطابق مع خدمة Python الحقيقية (فيه اختبارات بتتأكد منه).

    // POST {Ai:BaseUrl}/skin/analyze  (multipart: image)
    public record SkinAnalysisResult
    {
        public string Condition { get; init; } = string.Empty;
        public string? ConditionAr { get; init; }
        public double Confidence { get; init; }
        public RiskLevel RiskLevel { get; init; }

        // الحالات المحتملة بنسبها، الأعلى الأول (إكزيما 0.78، التهاب جلد 0.15...)
        public List<PredictionResult> TopPredictions { get; init; } = new();

        // التوصية اللي بتظهر للمريض، زي "يُفضّل متابعة مع دكتور جلدية"
        public string? Recommendation { get; init; }

        public string? GradcamImageBase64 { get; init; }

        // الرد كامل زي ما جه، بيتخزّن في AiResponseJson
        [JsonIgnore]
        public string RawJson { get; init; } = string.Empty;
    }

    public record PredictionResult(string Label, string? LabelAr, double Confidence);

    public record VitalValues(
        int? HeartRate,
        int? SystolicPressure,
        int? DiastolicPressure,
        double? BloodSugar,
        double? Temperature,
        int? OxygenSaturation,
        DateTime RecordedAt,
        string? Note = null);

    // chronic_conditions بتتبعت قايمة، زي ["سكر", "ضغط"]
    public record PatientContext(int? Age, string? Gender, IReadOnlyList<string> ChronicConditions)
    {
        public static PatientContext From(Patient patient) =>
            new(patient.AgeOn(DateTime.UtcNow), patient.Gender, patient.ChronicConditions);
    }

    // POST {Ai:BaseUrl}/vitals/assess  (JSON)
    // history = آخر قياسات المريض، عشان الـ AI يعرف إذا كان القياس غريب عليه هو بالذات
    public record VitalsAssessmentRequest(VitalValues Reading, IReadOnlyList<VitalValues> History, PatientContext Patient);

    public record VitalsAssessmentResult
    {
        public string Assessment { get; init; } = string.Empty;
        public RiskLevel RiskLevel { get; init; }
        public bool IsUnusualForPatient { get; init; }

        // تنبيه مبكر من تحليل النمط (null لو مفيش)، زي "نسبة الأكسجين بتقل في آخر 6 قراءات"
        public string? TrendAlert { get; init; }

        [JsonIgnore]
        public string RawJson { get; init; } = string.Empty;
    }

    // role = "patient" أو "assistant"
    public record ChatMessage(string Role, string Content);

    // POST {Ai:BaseUrl}/assistant/chat  (JSON)
    // POST {Ai:BaseUrl}/assistant/voice (multipart: audio + context فيه نفس الـ JSON ده كنص)
    public record AssistantChatRequest(IReadOnlyList<ChatMessage> Messages, PatientContext Patient);

    public record AssistantReplyResult
    {
        // في الصوت بس: النص اللي الـ AI طلّعه من التسجيل
        public string? Transcript { get; init; }

        public string Reply { get; init; } = string.Empty;

        // true لما المساعد يخلّص ويطلّع النتيجة. في الصوت بييجي true من أول تسجيلة
        public bool IsFinal { get; init; }
        public RiskLevel? RiskLevel { get; init; }

        // الأعراض اللي اتفهمت من الكلام (صداع، سخونية، من يومين...) ونصيحة للمريض
        public List<string> Symptoms { get; init; } = new();
        public string? Advice { get; init; }

        public string? Report { get; init; }

        [JsonIgnore]
        public string RawJson { get; init; } = string.Empty;
    }
}
