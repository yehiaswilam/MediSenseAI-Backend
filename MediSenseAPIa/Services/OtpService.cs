using System.Security.Cryptography;
using MediSenseAPIa.Data;
using MediSenseAPIa.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Services
{
    public enum OtpStatus
    {
        Success,
        WrongCode,
        Locked,
        Expired
    }

    public record OtpResult(OtpStatus Status, int RemainingAttempts = 0);

    // الأكواد اللي بتتبعت على الإيميل (تأكيد الحساب، وتغيير الباسورد):
    // - 6 أرقام عشوائية بـ RandomNumberGenerator (مش Random العادي عشان ميتخمّنش)
    // - متخزّنة hashed، فلو الداتابيز اتسرّبت محدش يقدر يقرا الأكواد
    // - صالحة 10 دقايق، وبتتقفل بعد 5 محاولات غلط
    public class OtpService
    {
        public const int LifetimeMinutes = 10;
        public const int MaxAttempts = 5;
        public const int ResendCooldownSeconds = 60;

        private readonly AppDbContext _db;
        private readonly IPasswordHasher<EmailOtp> _hasher;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<OtpService> _logger;

        public OtpService(AppDbContext db, IPasswordHasher<EmailOtp> hasher, IEmailSender emailSender, ILogger<OtpService> logger)
        {
            _db = db;
            _hasher = hasher;
            _emailSender = emailSender;
            _logger = logger;
        }

        // بيرجّع false لو الإيميل متبعتش (الحساب بيفضل زي ما هو، ويقدر يطلب كود تاني)
        public async Task<bool> CreateAndSendAsync(User user, OtpPurpose purpose, CancellationToken cancellationToken)
        {
            // أي كود قديم لنفس الإيميل ونفس الغرض بيتلغي
            await _db.EmailOtps
                .Where(o => o.Email == user.Email && o.Purpose == purpose)
                .ExecuteDeleteAsync(cancellationToken);

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            var otp = new EmailOtp
            {
                Email = user.Email,
                Purpose = purpose,
                ExpiresAt = DateTime.UtcNow.AddMinutes(LifetimeMinutes),
            };
            otp.CodeHash = _hasher.HashPassword(otp, code);

            _db.EmailOtps.Add(otp);
            await _db.SaveChangesAsync(cancellationToken);

            var (subject, reason) = purpose == OtpPurpose.PasswordReset
                ? ("كود تغيير كلمة السر في MediSense AI", "كود تغيير كلمة السر")
                : ("كود تأكيد حسابك في MediSense AI", "كود تأكيد حسابك");

            var body =
                $"مرحبًا {user.FullName}،\n\n" +
                $"{reason} في MediSense AI هو: {code}\n" +
                $"الكود صالح لمدة {LifetimeMinutes} دقائق.\n\n" +
                "إذا لم تطلب هذا الكود، تجاهل هذه الرسالة.";

            try
            {
                await _emailSender.SendAsync(user.Email, subject, body, cancellationToken);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not send the {Purpose} email to {Email}", purpose, user.Email);
                return false;
            }
        }

        public async Task<OtpResult> VerifyAsync(string email, OtpPurpose purpose, string code, CancellationToken cancellationToken)
        {
            var otp = await _db.EmailOtps
                .Where(o => o.Email == email && o.Purpose == purpose)
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (otp == null || otp.ExpiresAt <= DateTime.UtcNow)
            {
                return new OtpResult(OtpStatus.Expired);
            }

            if (otp.FailedAttempts >= MaxAttempts)
            {
                return new OtpResult(OtpStatus.Locked);
            }

            if (_hasher.VerifyHashedPassword(otp, otp.CodeHash, code) == PasswordVerificationResult.Failed)
            {
                otp.FailedAttempts++;
                await _db.SaveChangesAsync(cancellationToken);

                return otp.FailedAttempts >= MaxAttempts
                    ? new OtpResult(OtpStatus.Locked)
                    : new OtpResult(OtpStatus.WrongCode, MaxAttempts - otp.FailedAttempts);
            }

            // الكود صح: بيتمسح عشان ميتستخدمش تاني
            _db.EmailOtps.Remove(otp);
            await _db.SaveChangesAsync(cancellationToken);
            return new OtpResult(OtpStatus.Success);
        }

        public async Task<int> SecondsUntilResendAllowedAsync(string email, OtpPurpose purpose, CancellationToken cancellationToken)
        {
            var lastSent = await _db.EmailOtps
                .Where(o => o.Email == email && o.Purpose == purpose)
                .MaxAsync(o => (DateTime?)o.CreatedAt, cancellationToken);

            if (lastSent == null)
            {
                return 0;
            }

            var waited = (int)(DateTime.UtcNow - lastSent.Value).TotalSeconds;
            return Math.Max(0, ResendCooldownSeconds - waited);
        }
    }
}
