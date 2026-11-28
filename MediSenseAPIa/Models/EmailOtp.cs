namespace MediSenseAPIa.Models
{
    // كود تأكيد الإيميل. الكود نفسه مش متخزّن، متخزّن الـ hash بتاعه بس
    public class EmailOtp
    {
        public int Id { get; set; }
        public string Email { get; set; } = string.Empty;
        public OtpPurpose Purpose { get; set; } = OtpPurpose.EmailVerification;
        public string CodeHash { get; set; } = string.Empty;

        // صالح 10 دقايق، وبيتقفل بعد 5 محاولات غلط
        public DateTime ExpiresAt { get; set; }
        public int FailedAttempts { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
