using System.ComponentModel.DataAnnotations;
using MediSenseAPIa.Models;

namespace MediSenseAPIa.Dtos
{
    public class RegisterPatientRequest
    {
        [Required, MaxLength(200)]
        public string FullName { get; set; } = string.Empty;

        // الإيميل لكود التأكيد، والموبايل للدخول وللتواصل
        [Required, EmailAddress, MaxLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Phone { get; set; } = string.Empty;

        [Required, MinLength(8), MaxLength(100)]
        public string Password { get; set; } = string.Empty;

        public DateOnly? DateOfBirth { get; set; }

        [MaxLength(20)]
        public string? Gender { get; set; }

        [RegularExpression("^(A|B|AB|O)[+-]$", ErrorMessage = "Blood type must be one of A+, A-, B+, B-, AB+, AB-, O+, O-.")]
        public string? BloodType { get; set; }

        // زي ["سكر", "ضغط"] (اختياري)
        [MaxLength(20)]
        public List<string>? ChronicConditions { get; set; }

        // لازم يوافق على الشروط عشان يكمّل
        [Range(typeof(bool), "true", "true", ErrorMessage = "لازم توافق على الشروط.")]
        public bool AcceptTerms { get; set; }
    }

    // بيتبعت multipart/form-data عشان فيه صورة الكارنيه
    public class RegisterDoctorRequest
    {
        [Required, MaxLength(200)]
        public string FullName { get; set; } = string.Empty;

        [Required, EmailAddress, MaxLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Phone { get; set; } = string.Empty;

        [Required, MinLength(8), MaxLength(100)]
        public string Password { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string Specialty { get; set; } = string.Empty;

        [Required, MaxLength(300)]
        public string Workplace { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string LicenseNumber { get; set; } = string.Empty;

        [Required]
        public IFormFile? LicenseImage { get; set; }
    }

    public record VerifyOtpRequest(
        [Required, EmailAddress] string Email,
        [Required, RegularExpression("^[0-9]{6}$", ErrorMessage = "The code must be 6 digits.")] string Code);

    public record ResendOtpRequest([Required, EmailAddress] string Email);

    // الدخول بالإيميل أو برقم الموبايل
    public record LoginRequest([Required, MaxLength(256)] string EmailOrPhone, [Required] string Password);

    // نسيت كلمة السر: بيتبعت كود على الإيميل المسجّل
    public record ForgotPasswordRequest([Required, MaxLength(256)] string EmailOrPhone);

    public record ResetPasswordRequest(
        [Required, MaxLength(256)] string EmailOrPhone,
        [Required, RegularExpression("^[0-9]{6}$", ErrorMessage = "The code must be 6 digits.")] string Code,
        [Required, MinLength(8), MaxLength(100)] string NewPassword);

    public record MessageResponse(string Message);

    public record RegisterResponse(string Message, string Email, bool EmailSent);

    public record UserDto(int Id, string FullName, string Email, string? Phone, UserRole Role);

    public record AuthResponse(string Token, DateTime ExpiresAt, UserDto User);

    public record MeResponse(
        int Id,
        string FullName,
        string Email,
        string? Phone,
        UserRole Role,
        bool EmailConfirmed,
        DoctorStatus? DoctorStatus,
        int? LinkedDoctorId);
}
