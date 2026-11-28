using MediSenseAPIa.Data;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Controllers
{
    [Route("api/patient")]
    [Authorize(Roles = nameof(UserRole.Patient))]
    public class PatientController : AppControllerBase
    {
        private static readonly string[] ResultTypes = { "all", "skin", "voice", "vitals" };

        private readonly AppDbContext _db;
        private readonly NotificationService _notifications;

        public PatientController(AppDbContext db, NotificationService notifications)
        {
            _db = db;
            _notifications = notifications;
        }

        // GET: api/patient/profile (بيانات المريض والدكتور المربوط بيه)
        [HttpGet("profile")]
        public async Task<ActionResult<PatientProfileDto>> GetProfile(CancellationToken cancellationToken)
        {
            var patient = await LoadCurrentPatientAsync(cancellationToken);
            return patient == null ? NotFound() : patient.ToProfileDto();
        }

        // PUT: api/patient/profile (تعديل البيانات)
        [HttpPut("profile")]
        public async Task<ActionResult<PatientProfileDto>> UpdateProfile(UpdatePatientProfileRequest request, CancellationToken cancellationToken)
        {
            var patient = await LoadCurrentPatientAsync(cancellationToken);
            if (patient == null)
            {
                return NotFound();
            }

            var phone = PhoneNumbers.Normalize(request.Phone);
            if (phone == null)
            {
                return FieldError(nameof(request.Phone), PhoneNumbers.InvalidMessage);
            }

            if (await _db.Users.AnyAsync(u => u.Phone == phone && u.Id != patient.UserId, cancellationToken))
            {
                return Error(StatusCodes.Status409Conflict, "رقم الموبايل ده متسجّل لحساب تاني.");
            }

            if (!TryCleanList(request.ChronicConditions, out var chronicConditions))
            {
                return FieldError(nameof(request.ChronicConditions), "كل مرض لازم يكون أقل من 50 حرف.");
            }

            patient.User.FullName = request.FullName.Trim();
            patient.User.Phone = phone;
            patient.DateOfBirth = request.DateOfBirth;
            patient.Gender = request.Gender;
            patient.BloodType = request.BloodType;
            patient.ChronicConditions = chronicConditions;
            await _db.SaveChangesAsync(cancellationToken);

            return patient.ToProfileDto();
        }

        // GET: api/patient/doctors/MS-1234 (زرار "دوّر على الدكتور": بيانات الدكتور قبل الربط)
        [HttpGet("doctors/{code}")]
        public async Task<ActionResult<DoctorSummaryDto>> FindDoctor(string code, CancellationToken cancellationToken)
        {
            var doctor = await FindApprovedDoctorAsync(code, cancellationToken);
            return doctor == null
                ? Error(StatusCodes.Status404NotFound, "مفيش دكتور متوافق عليه بالكود ده.")
                : doctor.ToSummaryDto();
        }

        // POST: api/patient/link-doctor (الربط بدكتور بالكود بتاعه، زي MS-1234)
        // المريض مربوط بدكتور واحد بس. عشان يربط بدكتور تاني لازم يفك الربط الأول
        [HttpPost("link-doctor")]
        public async Task<ActionResult<PatientProfileDto>> LinkDoctor(LinkDoctorRequest request, CancellationToken cancellationToken)
        {
            var patient = await LoadCurrentPatientAsync(cancellationToken);
            if (patient == null)
            {
                return NotFound();
            }

            var doctor = await FindApprovedDoctorAsync(request.DoctorCode, cancellationToken);
            if (doctor == null)
            {
                return Error(StatusCodes.Status404NotFound, "مفيش دكتور متوافق عليه بالكود ده.");
            }

            if (patient.DoctorId == doctor.Id)
            {
                return patient.ToProfileDto();
            }

            if (patient.DoctorId != null)
            {
                return Error(StatusCodes.Status409Conflict, "إنت مربوط بدكتور بالفعل. فك الربط الأول عشان تربط بدكتور تاني.");
            }

            patient.Doctor = doctor;
            patient.LinkedAt = DateTime.UtcNow;
            _notifications.Add(doctor.UserId, NotificationTypes.PatientLinked, "مريض جديد",
                $"{patient.User.FullName} اتربط بيك كدكتور متابع.", patient.Id, patient.Id);
            await _db.SaveChangesAsync(cancellationToken);

            return patient.ToProfileDto();
        }

        // DELETE: api/patient/link-doctor (فك الربط بالدكتور)
        [HttpDelete("link-doctor")]
        public async Task<IActionResult> UnlinkDoctor(CancellationToken cancellationToken)
        {
            var patient = await LoadCurrentPatientAsync(cancellationToken);
            if (patient == null)
            {
                return NotFound();
            }

            if (patient.Doctor != null)
            {
                _notifications.Add(patient.Doctor.UserId, NotificationTypes.PatientUnlinked, "مريض فك الربط",
                    $"{patient.User.FullName} فك الربط معاك.", patient.Id, patient.Id);

                patient.DoctorId = null;
                patient.Doctor = null;
                patient.LinkedAt = null;
                await _db.SaveChangesAsync(cancellationToken);
            }

            return NoContent();
        }

        // GET: api/patient/results?type=all|skin|voice|vitals (شاشة "نتايجي": كل النتايج في قايمة واحدة، الأحدث الأول)
        [HttpGet("results")]
        public async Task<ActionResult<List<PatientResultDto>>> Results([FromQuery] string type = "all", [FromQuery] int take = 50,
            CancellationToken cancellationToken = default)
        {
            type = type.Trim().ToLowerInvariant();
            if (!ResultTypes.Contains(type))
            {
                return FieldError(nameof(type), "النوع لازم يكون all أو skin أو voice أو vitals.");
            }

            take = Math.Clamp(take, 1, 200);
            var patientId = await _db.Patients.Where(p => p.UserId == CurrentUserId).Select(p => p.Id).FirstAsync(cancellationToken);
            var results = new List<PatientResultDto>();

            if (type is "all" or "skin")
            {
                var scans = await _db.SkinScans
                    .Where(s => s.PatientId == patientId)
                    .OrderByDescending(s => s.CreatedAt)
                    .Take(take)
                    .Select(s => new { s.Id, s.ConditionName, s.ConditionNameAr, s.Confidence, s.RiskLevel, s.CreatedAt, s.DoctorNotifiedAt, s.ReviewedAt })
                    .ToListAsync(cancellationToken);

                results.AddRange(scans.Select(s => new PatientResultDto("skin", s.Id,
                    "فحص جلد · " + Mappings.SkinSummary(s.ConditionName, s.ConditionNameAr, s.Confidence),
                    s.RiskLevel, s.CreatedAt, s.DoctorNotifiedAt != null, s.ReviewedAt != null)));
            }

            if (type is "all" or "voice")
            {
                var sessions = await _db.AssistantSessions
                    .Where(s => s.PatientId == patientId && s.Status == SessionStatus.Completed && s.RiskLevel != null)
                    .OrderByDescending(s => s.CreatedAt)
                    .Take(take)
                    .Select(s => new { s.Id, s.Symptoms, Risk = s.RiskLevel!.Value, At = s.EndedAt ?? s.CreatedAt, s.DoctorNotifiedAt, s.ReviewedAt })
                    .ToListAsync(cancellationToken);

                results.AddRange(sessions.Select(s => new PatientResultDto("voice", s.Id, Mappings.VoiceSummary(s.Symptoms),
                    s.Risk, s.At, s.DoctorNotifiedAt != null, s.ReviewedAt != null)));
            }

            if (type is "all" or "vitals")
            {
                var readings = await _db.VitalReadings
                    .Where(v => v.PatientId == patientId)
                    .OrderByDescending(v => v.RecordedAt)
                    .Take(take)
                    .ToListAsync(cancellationToken);

                results.AddRange(readings.Select(v => new PatientResultDto("vitals", v.Id, Mappings.VitalsSummary(v),
                    v.RiskLevel, v.RecordedAt, v.DoctorNotifiedAt != null, false)));
            }

            return results.OrderByDescending(r => r.CreatedAt).Take(take).ToList();
        }

        private Task<Doctor?> FindApprovedDoctorAsync(string code, CancellationToken cancellationToken)
        {
            var normalized = code.Trim().ToUpperInvariant();
            return _db.Doctors
                .Include(d => d.User)
                .FirstOrDefaultAsync(d => d.Code == normalized && d.Status == DoctorStatus.Approved, cancellationToken);
        }

        private Task<Patient?> LoadCurrentPatientAsync(CancellationToken cancellationToken)
        {
            return _db.Patients
                .Include(p => p.User)
                .Include(p => p.Doctor).ThenInclude(d => d!.User)
                .FirstOrDefaultAsync(p => p.UserId == CurrentUserId, cancellationToken);
        }
    }
}
