using System.Security.Cryptography;
using MediSenseAPIa.Data;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Controllers
{
    // رحلة الدخول: تسجيل ← كود OTP على الإيميل ← تأكيد الكود ← دخول (بالإيميل أو الموبايل) ← JWT
    [Route("api/auth")]
    public class AuthController : AppControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IPasswordHasher<User> _passwordHasher;
        private readonly TokenService _tokens;
        private readonly OtpService _otp;
        private readonly FileStorage _files;
        private readonly NotificationService _notifications;

        public AuthController(AppDbContext db, IPasswordHasher<User> passwordHasher, TokenService tokens,
            OtpService otp, FileStorage files, NotificationService notifications)
        {
            _db = db;
            _passwordHasher = passwordHasher;
            _tokens = tokens;
            _otp = otp;
            _files = files;
            _notifications = notifications;
        }

        // POST: api/auth/register/patient (تسجيل مريض جديد)
        [HttpPost("register/patient")]
        public async Task<ActionResult<RegisterResponse>> RegisterPatient(RegisterPatientRequest request, CancellationToken cancellationToken)
        {
            var email = NormalizeEmail(request.Email);
            var phone = PhoneNumbers.Normalize(request.Phone);
            if (phone == null)
            {
                return FieldError(nameof(request.Phone), PhoneNumbers.InvalidMessage);
            }

            if (!TryCleanList(request.ChronicConditions, out var chronicConditions))
            {
                return FieldError(nameof(request.ChronicConditions), "كل مرض لازم يكون أقل من 50 حرف.");
            }

            var taken = await CheckEmailAndPhoneAsync(email, phone, cancellationToken);
            if (taken != null)
            {
                return taken;
            }

            var user = NewUser(request.FullName, email, phone, request.Password, UserRole.Patient);
            user.AcceptedTermsAt = DateTime.UtcNow;
            user.Patient = new Patient
            {
                DateOfBirth = request.DateOfBirth,
                Gender = request.Gender,
                BloodType = request.BloodType,
                ChronicConditions = chronicConditions,
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync(cancellationToken);

            var emailSent = await _otp.CreateAndSendAsync(user, OtpPurpose.EmailVerification, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, RegisteredResponse(email, emailSent));
        }

        // POST: api/auth/register/doctor (تسجيل دكتور جديد مع صورة الكارنيه، multipart/form-data)
        [HttpPost("register/doctor")]
        [Consumes("multipart/form-data")]
        public async Task<ActionResult<RegisterResponse>> RegisterDoctor([FromForm] RegisterDoctorRequest request, CancellationToken cancellationToken)
        {
            var imageError = UploadRules.ValidateImage(request.LicenseImage);
            if (imageError != null)
            {
                return FieldError(nameof(request.LicenseImage), imageError);
            }

            var email = NormalizeEmail(request.Email);
            var phone = PhoneNumbers.Normalize(request.Phone);
            if (phone == null)
            {
                return FieldError(nameof(request.Phone), PhoneNumbers.InvalidMessage);
            }

            var taken = await CheckEmailAndPhoneAsync(email, phone, cancellationToken);
            if (taken != null)
            {
                return taken;
            }

            string licensePath;
            await using (var image = request.LicenseImage!.OpenReadStream())
            {
                licensePath = await _files.SaveAsync(image, "licenses", UploadRules.NormalizedExtension(request.LicenseImage), cancellationToken);
            }

            var user = NewUser(request.FullName, email, phone, request.Password, UserRole.Doctor);
            user.Doctor = new Doctor
            {
                Specialty = request.Specialty.Trim(),
                Workplace = request.Workplace.Trim(),
                LicenseNumber = request.LicenseNumber.Trim(),
                LicenseImagePath = licensePath,
                Status = DoctorStatus.Pending,
                Code = await GenerateDoctorCodeAsync(cancellationToken),
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync(cancellationToken);

            // الأدمن بيتنبّه إن فيه دكتور مستني الموافقة
            await _notifications.NotifyAdminsAsync(NotificationTypes.DoctorPendingApproval, "دكتور جديد مستني الموافقة",
                $"د. {user.FullName} ({user.Doctor.Specialty}) سجّل ومستني مراجعة الكارنيه.", user.Doctor.Id, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);

            var emailSent = await _otp.CreateAndSendAsync(user, OtpPurpose.EmailVerification, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, RegisteredResponse(email, emailSent));
        }

        // POST: api/auth/verify-otp (تأكيد الإيميل بالكود، وبيرجّع token على طول)
        [HttpPost("verify-otp")]
        public async Task<ActionResult<AuthResponse>> VerifyOtp(VerifyOtpRequest request, CancellationToken cancellationToken)
        {
            var email = NormalizeEmail(request.Email);
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
            if (user == null)
            {
                return Error(StatusCodes.Status400BadRequest, "الكود غير صحيح أو انتهت صلاحيته.");
            }

            if (user.EmailConfirmed)
            {
                return Error(StatusCodes.Status400BadRequest, "الإيميل متأكد بالفعل. سجّل دخول.");
            }

            var otpError = OtpError(await _otp.VerifyAsync(email, OtpPurpose.EmailVerification, request.Code, cancellationToken));
            if (otpError != null)
            {
                return otpError;
            }

            user.EmailConfirmed = true;
            await _db.SaveChangesAsync(cancellationToken);
            return _tokens.CreateAuthResponse(user);
        }

        // POST: api/auth/resend-otp (طلب كود تأكيد جديد)
        [HttpPost("resend-otp")]
        public async Task<ActionResult<MessageResponse>> ResendOtp(ResendOtpRequest request, CancellationToken cancellationToken)
        {
            var email = NormalizeEmail(request.Email);
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

            // نفس الرد سواء الإيميل موجود أو لأ، عشان محدش يعرف مين متسجّل عندنا
            if (user != null && !user.EmailConfirmed)
            {
                var waitSeconds = await _otp.SecondsUntilResendAllowedAsync(email, OtpPurpose.EmailVerification, cancellationToken);
                if (waitSeconds > 0)
                {
                    return Error(StatusCodes.Status429TooManyRequests, $"استنى {waitSeconds} ثانية قبل ما تطلب كود جديد.");
                }

                await _otp.CreateAndSendAsync(user, OtpPurpose.EmailVerification, cancellationToken);
            }

            return new MessageResponse("لو الحساب موجود ومش متأكد، اتبعت كود جديد على الإيميل.");
        }

        // POST: api/auth/login (الدخول بالإيميل أو برقم الموبايل)
        [HttpPost("login")]
        public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
        {
            var user = await FindByEmailOrPhoneAsync(request.EmailOrPhone, cancellationToken);

            var check = user == null
                ? PasswordVerificationResult.Failed
                : _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

            // نفس الرسالة لو الحساب مش موجود أو الباسورد غلط
            if (user == null || check == PasswordVerificationResult.Failed)
            {
                return Error(StatusCodes.Status401Unauthorized, "بيانات الدخول أو كلمة السر غلط.");
            }

            if (!user.EmailConfirmed)
            {
                return Error(StatusCodes.Status403Forbidden, "لازم تأكد الإيميل الأول بالكود اللي اتبعتلك.");
            }

            if (check == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
                await _db.SaveChangesAsync(cancellationToken);
            }

            return _tokens.CreateAuthResponse(user);
        }

        // POST: api/auth/forgot-password (نسيت كلمة السر: كود على الإيميل المسجّل)
        [HttpPost("forgot-password")]
        public async Task<ActionResult<MessageResponse>> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken)
        {
            var user = await FindByEmailOrPhoneAsync(request.EmailOrPhone, cancellationToken);

            // نفس الرد سواء الحساب موجود أو لأ
            if (user != null && user.EmailConfirmed)
            {
                var waitSeconds = await _otp.SecondsUntilResendAllowedAsync(user.Email, OtpPurpose.PasswordReset, cancellationToken);
                if (waitSeconds > 0)
                {
                    return Error(StatusCodes.Status429TooManyRequests, $"استنى {waitSeconds} ثانية قبل ما تطلب كود جديد.");
                }

                await _otp.CreateAndSendAsync(user, OtpPurpose.PasswordReset, cancellationToken);
            }

            return new MessageResponse("لو الحساب موجود، اتبعت كود تغيير كلمة السر على الإيميل المسجّل.");
        }

        // POST: api/auth/reset-password (كلمة سر جديدة بالكود، وبيرجّع token على طول)
        [HttpPost("reset-password")]
        public async Task<ActionResult<AuthResponse>> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
        {
            var user = await FindByEmailOrPhoneAsync(request.EmailOrPhone, cancellationToken);
            if (user == null)
            {
                return Error(StatusCodes.Status400BadRequest, "الكود غير صحيح أو انتهت صلاحيته.");
            }

            var otpError = OtpError(await _otp.VerifyAsync(user.Email, OtpPurpose.PasswordReset, request.Code, cancellationToken));
            if (otpError != null)
            {
                return otpError;
            }

            user.PasswordHash = _passwordHasher.HashPassword(user, request.NewPassword);
            await _db.SaveChangesAsync(cancellationToken);
            return _tokens.CreateAuthResponse(user);
        }

        // GET: api/auth/me (بيانات اليوزر اللي عامل دخول)
        [Authorize]
        [HttpGet("me")]
        public async Task<ActionResult<MeResponse>> Me(CancellationToken cancellationToken)
        {
            var user = await _db.Users
                .Include(u => u.Patient)
                .Include(u => u.Doctor)
                .FirstOrDefaultAsync(u => u.Id == CurrentUserId, cancellationToken);

            if (user == null)
            {
                return Unauthorized();
            }

            return new MeResponse(user.Id, user.FullName, user.Email, user.Phone, user.Role, user.EmailConfirmed,
                user.Doctor?.Status, user.Patient?.DoctorId);
        }

        private User NewUser(string fullName, string email, string phone, string password, UserRole role)
        {
            var user = new User { FullName = fullName.Trim(), Email = email, Phone = phone, Role = role };
            user.PasswordHash = _passwordHasher.HashPassword(user, password);
            return user;
        }

        private async Task<ActionResult?> CheckEmailAndPhoneAsync(string email, string phone, CancellationToken cancellationToken)
        {
            if (await _db.Users.AnyAsync(u => u.Email == email, cancellationToken))
            {
                return Error(StatusCodes.Status409Conflict, "الإيميل ده متسجّل قبل كده.");
            }

            if (await _db.Users.AnyAsync(u => u.Phone == phone, cancellationToken))
            {
                return Error(StatusCodes.Status409Conflict, "رقم الموبايل ده متسجّل قبل كده.");
            }

            return null;
        }

        private Task<User?> FindByEmailOrPhoneAsync(string emailOrPhone, CancellationToken cancellationToken)
        {
            if (PhoneNumbers.LooksLikeEmail(emailOrPhone))
            {
                var email = NormalizeEmail(emailOrPhone);
                return _db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
            }

            var phone = PhoneNumbers.Normalize(emailOrPhone);
            return phone == null
                ? Task.FromResult<User?>(null)
                : _db.Users.FirstOrDefaultAsync(u => u.Phone == phone, cancellationToken);
        }

        private ActionResult? OtpError(OtpResult result) => result.Status switch
        {
            OtpStatus.WrongCode => Error(StatusCodes.Status400BadRequest, $"الكود غلط. فاضل {result.RemainingAttempts} محاولات."),
            OtpStatus.Locked => Error(StatusCodes.Status429TooManyRequests, "الكود اتقفل بعد 5 محاولات غلط. اطلب كود جديد."),
            OtpStatus.Expired => Error(StatusCodes.Status400BadRequest, "الكود انتهت صلاحيته. اطلب كود جديد."),
            _ => null,
        };

        private static RegisterResponse RegisteredResponse(string email, bool emailSent)
        {
            var message = emailSent
                ? "تم إنشاء الحساب، واتبعت كود التأكيد على إيميلك."
                : "تم إنشاء الحساب، بس معرفناش نبعت الإيميل دلوقتي. اطلب كود جديد.";
            return new RegisterResponse(message, email, emailSent);
        }

        // كود الدكتور: MS- وبعده 4 أرقام عشوائية مش متكررة
        private async Task<string> GenerateDoctorCodeAsync(CancellationToken cancellationToken)
        {
            for (var attempt = 0; attempt < 50; attempt++)
            {
                var code = $"MS-{RandomNumberGenerator.GetInt32(1000, 10000)}";
                if (!await _db.Doctors.AnyAsync(d => d.Code == code, cancellationToken))
                {
                    return code;
                }
            }

            throw new InvalidOperationException("Could not generate a unique doctor code.");
        }
    }
}
