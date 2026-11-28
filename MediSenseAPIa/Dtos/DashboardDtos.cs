using System.ComponentModel.DataAnnotations;
using MediSenseAPIa.Models;

namespace MediSenseAPIa.Dtos
{
    public record CountByDateDto(DateOnly Date, int Count);

    // ---------- الدكتور ----------

    public record DoctorMeDto(
        int Id,
        string FullName,
        string Email,
        string? Phone,
        string Specialty,
        string Workplace,
        string LicenseNumber,
        string Code,
        DoctorStatus Status,
        string? RejectionReason,
        int PatientCount);

    public record DoctorDashboardDto(
        int TotalPatients,
        int ActivityToday,          // "فحوصات النهارده"
        int OpenAlerts,             // "تنبيهات"
        int HighRiskPatientsLast7Days,
        int PendingSkinScanReviews,
        int PendingSessionReviews,
        int UnreadNotifications,
        IReadOnlyDictionary<RiskLevel, int> RiskBreakdownLast7Days,
        IReadOnlyList<CountByDateDto> ActivityLast7Days);

    public record DoctorPatientListItemDto(
        int PatientId,
        string FullName,
        int? Age,
        string? Gender,
        IReadOnlyList<string> ChronicConditions,
        DateTime? LinkedAt,
        RiskLevel? HighestRiskLast7Days,
        string? LatestEventSummary,   // زي "الأكسجين بيقل · إكزيما 78%"
        DateTime? LatestEventAt,
        bool NeedsReview,             // فيه نتايج AI مستنية مراجعته
        DateTime? LastActivityAt);

    public record DoctorPatientDetailDto(
        PatientProfileDto Profile,
        IReadOnlyList<SkinScanDto> SkinScans,
        IReadOnlyList<VitalReadingDto> VitalReadings,
        IReadOnlyList<VitalsDailyAverageDto> VitalsDailyAverages,
        IReadOnlyList<AssistantSessionSummaryDto> AssistantSessions);

    // تنبيه في شاشة "التنبيهات" عند الدكتور
    public record DoctorAlertDto(
        int Id,
        int? PatientId,
        string? PatientName,
        string Type,
        string Title,
        string Message,
        RiskLevel? RiskLevel,
        int? RelatedId,
        DateTime CreatedAt,
        DateTime? HandledAt);

    // رسالة أو نصيحة من الدكتور للمريض
    public record DoctorMessageRequest([Required, MaxLength(1000)] string Text);

    // ---------- الأدمن ----------

    public record AdminDashboardDto(
        int TotalPatients,
        int TotalDoctors,
        int PendingDoctors,
        int ApprovedDoctors,
        int RejectedDoctors,
        int TotalSkinScans,
        int TotalVitalReadings,
        int TotalAssistantSessions,
        int HighRiskCasesLast7Days);

    public record DailyStatsDto(DateOnly Date, int NewPatients, int NewDoctors, int SkinScans, int VitalReadings, int AssistantSessions);

    public record ConditionCountDto(string ConditionName, int Count);

    public record AdminStatsDto(
        int Days,
        IReadOnlyList<DailyStatsDto> Daily,
        IReadOnlyDictionary<RiskLevel, int> SkinScanRiskDistribution,
        IReadOnlyList<ConditionCountDto> TopConditions);

    public record AdminDoctorDto(
        int Id,
        string FullName,
        string Email,
        string? Phone,
        bool EmailConfirmed,
        string Specialty,
        string Workplace,
        string LicenseNumber,
        string Code,
        DoctorStatus Status,
        string? RejectionReason,
        DateTime RegisteredAt,
        DateTime? ReviewedAt,
        int PatientCount,
        string LicenseImageUrl);

    public record RejectDoctorRequest([Required, MaxLength(500)] string Reason);
}
