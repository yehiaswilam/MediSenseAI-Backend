using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using MediSenseAPIa.Models;

namespace MediSenseAPIa.Dtos
{
    // ---------- فحص الجلد ----------

    // بيتبعت multipart/form-data، والصورة في حقل اسمه image
    public class CreateSkinScanRequest
    {
        [Required]
        public IFormFile? Image { get; set; }
    }

    public record ConditionPredictionDto(string Label, string? LabelAr, double Confidence);

    public record SkinScanDto(
        int Id,
        int PatientId,
        string ConditionName,
        string? ConditionNameAr,
        double Confidence,
        RiskLevel RiskLevel,
        IReadOnlyList<ConditionPredictionDto> Predictions,
        string? Recommendation,
        string ImageUrl,
        string? GradCamImageUrl,
        DateTime? DoctorNotifiedAt,
        ReviewDecision? ReviewDecision,
        string? DoctorDiagnosis,
        string? DoctorNotes,
        DateTime? ReviewedAt,
        DateTime CreatedAt,
        JsonElement? AiResponse);

    // ---------- القياسات الحيوية ----------

    // كل القياسات اختيارية، بس لازم واحد على الأقل. الحدود دي بتمنع الأرقام الغلط (زي 700 نبضة)
    public record CreateVitalReadingRequest(
        [Range(20, 250)] int? HeartRate,
        [Range(50, 260)] int? SystolicPressure,
        [Range(30, 160)] int? DiastolicPressure,
        [Range(20.0, 700.0)] double? BloodSugar,
        [Range(30.0, 45.0)] double? Temperature,
        [Range(50, 100)] int? OxygenSaturation,
        DateTime? RecordedAt,
        [MaxLength(500)] string? Note);

    public record VitalReadingDto(
        int Id,
        int PatientId,
        int? HeartRate,
        int? SystolicPressure,
        int? DiastolicPressure,
        double? BloodSugar,
        double? Temperature,
        int? OxygenSaturation,
        string? Note,
        string Assessment,
        RiskLevel RiskLevel,
        bool IsUnusualForPatient,
        string? TrendAlert,
        DateTime? DoctorNotifiedAt,
        DateTime RecordedAt);

    // متوسط القياسات لكل يوم (للرسومات في الداشبورد)
    public record VitalsDailyAverageDto(
        DateOnly Date,
        int ReadingsCount,
        double? HeartRate,
        double? SystolicPressure,
        double? DiastolicPressure,
        double? BloodSugar,
        double? Temperature,
        double? OxygenSaturation);

    // آخر قيمة لكل قياس (كروت شاشة القياسات الحيوية)
    public record VitalValueDto(double Value, RiskLevel RiskLevel, DateTime RecordedAt);

    public record BloodPressureDto(int Systolic, int Diastolic, RiskLevel RiskLevel, DateTime RecordedAt);

    public record VitalsSummaryDto(
        VitalReadingDto? LatestReading,
        VitalValueDto? HeartRate,
        BloodPressureDto? BloodPressure,
        VitalValueDto? Temperature,
        VitalValueDto? OxygenSaturation,
        VitalValueDto? BloodSugar,
        string? TrendAlert,
        DateTime? TrendAlertAt,
        IReadOnlyList<VitalReadingDto> Readings);

    // ---------- المساعد الصوتي ----------

    public record SendAssistantMessageRequest([Required, MaxLength(2000)] string Text);

    // بيتبعت multipart/form-data، والصوت في حقل اسمه audio
    public class SendAssistantVoiceRequest
    {
        [Required]
        public IFormFile? Audio { get; set; }
    }

    public record AssistantMessageDto(int Id, MessageSender Sender, string Content, bool HasAudio, DateTime CreatedAt);

    public record AssistantSessionSummaryDto(
        int Id,
        int PatientId,
        SessionStatus Status,
        RiskLevel? RiskLevel,
        IReadOnlyList<string> Symptoms,
        int MessageCount,
        DateTime CreatedAt,
        DateTime? EndedAt,
        DateTime? ReviewedAt);

    public record AssistantSessionDto(
        int Id,
        int PatientId,
        SessionStatus Status,
        RiskLevel? RiskLevel,
        IReadOnlyList<string> Symptoms,
        string? Advice,
        string? Report,
        DateTime? DoctorNotifiedAt,
        ReviewDecision? ReviewDecision,
        string? DoctorDiagnosis,
        string? DoctorNotes,
        DateTime? ReviewedAt,
        DateTime CreatedAt,
        DateTime? EndedAt,
        IReadOnlyList<AssistantMessageDto> Messages);

    // رد كل رسالة: رسالة المريض، ورد المساعد، وحالة الجلسة والنتيجة لو خلصت
    public record AssistantTurnDto(
        AssistantMessageDto PatientMessage,
        AssistantMessageDto AssistantMessage,
        SessionStatus SessionStatus,
        RiskLevel? RiskLevel,
        IReadOnlyList<string> Symptoms,
        string? Advice,
        string? Report);

    // ---------- مراجعة الدكتور ----------

    // Confirmed = تأكيد النتيجة، Modified = تعديل التشخيص (لازم يكتب التشخيص الجديد)
    public record ReviewRequest(
        [Required] ReviewDecision? Decision,
        [MaxLength(500)] string? Diagnosis,
        [MaxLength(2000)] string? Notes);

    // ---------- التنبيهات ----------

    public record NotificationDto(
        int Id,
        string Type,
        string Title,
        string Message,
        int? RelatedId,
        int? PatientId,
        RiskLevel? RiskLevel,
        bool IsRead,
        DateTime? HandledAt,
        DateTime CreatedAt);

    public record NotificationListDto(int UnreadCount, IReadOnlyList<NotificationDto> Items);

    public record UpdatedCountResponse(int Updated);
}
