using System.ComponentModel.DataAnnotations;
using MediSenseAPIa.Models;

namespace MediSenseAPIa.Dtos
{
    public record DoctorSummaryDto(int Id, string FullName, string Specialty, string Workplace, string Code);

    public record PatientProfileDto(
        int Id,
        string FullName,
        string Email,
        string? Phone,
        DateOnly? DateOfBirth,
        int? Age,
        string? Gender,
        string? BloodType,
        IReadOnlyList<string> ChronicConditions,
        DoctorSummaryDto? Doctor,
        DateTime? LinkedAt);

    public record UpdatePatientProfileRequest(
        [Required, MaxLength(200)] string FullName,
        [Required, MaxLength(20)] string Phone,
        DateOnly? DateOfBirth,
        [MaxLength(20)] string? Gender,
        [RegularExpression("^(A|B|AB|O)[+-]$", ErrorMessage = "Blood type must be one of A+, A-, B+, B-, AB+, AB-, O+, O-.")] string? BloodType,
        [MaxLength(20)] List<string>? ChronicConditions);

    public record LinkDoctorRequest([Required, MaxLength(10)] string DoctorCode);

    // عنصر في شاشة "نتايجي": فحص جلد أو تحليل صوت أو قياس، كلهم بنفس الشكل
    public record PatientResultDto(
        string Type,            // skin | voice | vitals
        int Id,
        string Title,           // زي "فحص جلد · إكزيما 78%" أو "الضغط 128/84"
        RiskLevel RiskLevel,
        DateTime CreatedAt,
        bool DoctorNotified,    // "اتبعت تنبيه"
        bool DoctorReviewed);   // "شافه دكتورك"
}
