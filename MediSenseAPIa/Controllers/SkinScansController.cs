using MediSenseAPIa.Data;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using MediSenseAPIa.Services.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Controllers
{
    [Route("api/skin/scans")]
    public class SkinScansController : AppControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IAiService _ai;
        private readonly FileStorage _files;
        private readonly NotificationService _notifications;
        private readonly ILogger<SkinScansController> _logger;

        public SkinScansController(AppDbContext db, IAiService ai, FileStorage files, NotificationService notifications,
            ILogger<SkinScansController> logger)
        {
            _db = db;
            _ai = ai;
            _files = files;
            _notifications = notifications;
            _logger = logger;
        }

        // POST: api/skin/scans (فحص جلد جديد، multipart/form-data والصورة في حقل image)
        // رحلة الفحص: الصورة تتحفظ ← تتبعت للـ AI ← النتيجة تتحفظ ← الدكتور يتنبّه لو الخطورة عالية
        [HttpPost]
        [Authorize(Roles = nameof(UserRole.Patient))]
        [Consumes("multipart/form-data")]
        public async Task<ActionResult<SkinScanDto>> Create([FromForm] CreateSkinScanRequest request, CancellationToken cancellationToken)
        {
            var imageError = UploadRules.ValidateImage(request.Image);
            if (imageError != null)
            {
                return FieldError(nameof(request.Image), imageError);
            }

            var image = request.Image!;
            var extension = UploadRules.NormalizedExtension(image);
            var patient = await _db.Patients
                .Include(p => p.User)
                .Include(p => p.Doctor)
                .FirstAsync(p => p.UserId == CurrentUserId, cancellationToken);

            // 1) الصورة تتحفظ على الديسك باسم عشوائي
            string imagePath;
            await using (var stream = image.OpenReadStream())
            {
                imagePath = await _files.SaveAsync(stream, "skin", extension, cancellationToken);
            }

            // 2) تتبعت للـ AI
            SkinAnalysisResult result;
            string? gradCamPath = null;
            try
            {
                await using var stream = image.OpenReadStream();
                result = await _ai.AnalyzeSkinAsync(stream, $"scan{extension}", UploadRules.ContentTypeFor(imagePath), cancellationToken);

                var gradCam = DecodeBase64(result.GradcamImageBase64);
                if (gradCam != null)
                {
                    gradCamPath = await _files.SaveAsync(gradCam, "gradcam", ".png", cancellationToken);
                }
            }
            catch
            {
                // لو الـ AI واقع، بنمسح الصورة عشان ميفضلش ملفات ملهاش فحص، والخطأ بيرجع 503
                _files.Delete(imagePath);
                _files.Delete(gradCamPath);
                throw;
            }

            // 3) النتيجة تتحفظ (الأعمدة المهمة + الحالات المحتملة + الرد كامل)
            var predictions = result.TopPredictions.Count > 0
                ? result.TopPredictions
                : new List<PredictionResult> { new(result.Condition, result.ConditionAr, result.Confidence) };

            var scan = new SkinScan
            {
                PatientId = patient.Id,
                ImagePath = imagePath,
                GradCamImagePath = gradCamPath,
                ConditionName = result.Condition,
                ConditionNameAr = result.ConditionAr,
                Confidence = result.Confidence,
                RiskLevel = result.RiskLevel,
                Recommendation = result.Recommendation,
                Predictions = predictions
                    .Select(p => new ConditionPrediction { Label = p.Label, LabelAr = p.LabelAr, Confidence = p.Confidence })
                    .ToList(),
                AiResponseJson = result.RawJson,
            };
            _db.SkinScans.Add(scan);
            await _db.SaveChangesAsync(cancellationToken);

            // 4) الدكتور يتنبّه تلقائي لو الخطورة عالية أو طارئة
            if (_notifications.NotifyDoctorIfHighRisk(patient, scan.RiskLevel, NotificationTypes.HighRiskSkinScan,
                    $"فحص جلد نتيجته {Mappings.SkinSummary(scan.ConditionName, scan.ConditionNameAr, scan.Confidence)} وخطورته {NotificationService.RiskText(scan.RiskLevel)}.",
                    scan.Id))
            {
                scan.DoctorNotifiedAt = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync(cancellationToken);

            return CreatedAtAction(nameof(GetById), new { id = scan.Id }, scan.ToDto());
        }

        // GET: api/skin/scans (كل فحوصات المريض، الأحدث الأول)
        [HttpGet]
        [Authorize(Roles = nameof(UserRole.Patient))]
        public async Task<ActionResult<List<SkinScanDto>>> GetMine(CancellationToken cancellationToken)
        {
            var scans = await _db.SkinScans
                .Where(s => s.Patient.UserId == CurrentUserId)
                .OrderByDescending(s => s.CreatedAt)
                .ToListAsync(cancellationToken);

            return scans.Select(s => s.ToDto()).ToList();
        }

        // GET: api/skin/scans/5 (فحص واحد)
        [HttpGet("{id:int}")]
        [Authorize(Roles = nameof(UserRole.Patient))]
        public async Task<ActionResult<SkinScanDto>> GetById(int id, CancellationToken cancellationToken)
        {
            var scan = await _db.SkinScans.FirstOrDefaultAsync(s => s.Id == id && s.Patient.UserId == CurrentUserId, cancellationToken);
            return scan == null ? NotFound() : scan.ToDto();
        }

        // POST: api/skin/scans/5/send-to-doctor (زرار "ابعت النتيجة لدكتورك")
        // النتيجة أصلاً بتظهر للدكتور، والزرار ده بيبعتله تنبيه عشان ياخد باله منها حتى لو مش خطيرة
        [HttpPost("{id:int}/send-to-doctor")]
        [Authorize(Roles = nameof(UserRole.Patient))]
        public async Task<ActionResult<SkinScanDto>> SendToDoctor(int id, CancellationToken cancellationToken)
        {
            var scan = await _db.SkinScans
                .Include(s => s.Patient).ThenInclude(p => p.User)
                .Include(s => s.Patient).ThenInclude(p => p.Doctor)
                .FirstOrDefaultAsync(s => s.Id == id && s.Patient.UserId == CurrentUserId, cancellationToken);

            if (scan == null)
            {
                return NotFound();
            }

            if (scan.Patient.Doctor == null)
            {
                return Error(StatusCodes.Status409Conflict, "اربط حسابك بدكتور الأول عشان تبعتله النتيجة.");
            }

            if (scan.DoctorNotifiedAt == null)
            {
                _notifications.NotifyDoctor(scan.Patient, NotificationTypes.SkinScanShared, "مريض بعتلك نتيجة فحص جلد",
                    $"فحص جلد: {Mappings.SkinSummary(scan.ConditionName, scan.ConditionNameAr, scan.Confidence)}.", scan.Id, scan.RiskLevel);
                scan.DoctorNotifiedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(cancellationToken);
            }

            return scan.ToDto();
        }

        // GET: api/skin/scans/5/image  أو  ?kind=gradcam (صورة الـ Grad-CAM)
        // مفيش صورة بتتقرا من غير صلاحية: المريض صاحب الصورة، أو دكتوره المتوافق عليه
        [HttpGet("{id:int}/image")]
        [Authorize(Roles = nameof(UserRole.Patient) + "," + nameof(UserRole.Doctor))]
        public async Task<IActionResult> GetImage(int id, [FromQuery] string? kind, CancellationToken cancellationToken)
        {
            var scan = await _db.SkinScans
                .Include(s => s.Patient).ThenInclude(p => p.Doctor)
                .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

            // بنرجّع 404 مش 403، عشان اللي ملوش صلاحية ميعرفش إن الفحص موجود أصلاً
            if (scan == null || !CanViewScan(scan))
            {
                return NotFound();
            }

            var path = string.Equals(kind, "gradcam", StringComparison.OrdinalIgnoreCase) ? scan.GradCamImagePath : scan.ImagePath;
            if (path == null || !_files.Exists(path))
            {
                return NotFound();
            }

            return File(_files.OpenRead(path), UploadRules.ContentTypeFor(path));
        }

        private bool CanViewScan(SkinScan scan)
        {
            if (User.IsInRole(nameof(UserRole.Patient)))
            {
                return scan.Patient.UserId == CurrentUserId;
            }

            var doctor = scan.Patient.Doctor;
            return User.IsInRole(nameof(UserRole.Doctor))
                   && doctor != null
                   && doctor.UserId == CurrentUserId
                   && doctor.Status == DoctorStatus.Approved;
        }

        private byte[]? DecodeBase64(string? base64)
        {
            if (string.IsNullOrWhiteSpace(base64))
            {
                return null;
            }

            try
            {
                return Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                _logger.LogWarning("The AI service sent a Grad-CAM image that is not valid base64; it was skipped.");
                return null;
            }
        }
    }
}
