using MediSenseAPIa.Data;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Controllers
{
    [Route("api/admin")]
    [Authorize(Roles = nameof(UserRole.Admin))]
    public class AdminController : AppControllerBase
    {
        private readonly AppDbContext _db;
        private readonly FileStorage _files;
        private readonly NotificationService _notifications;

        public AdminController(AppDbContext db, FileStorage files, NotificationService notifications)
        {
            _db = db;
            _files = files;
            _notifications = notifications;
        }

        // GET: api/admin/dashboard (أرقام عامة عن التطبيق)
        [HttpGet("dashboard")]
        public async Task<ActionResult<AdminDashboardDto>> Dashboard(CancellationToken cancellationToken)
        {
            var doctorsByStatus = await _db.Doctors
                .GroupBy(d => d.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            int DoctorsWith(DoctorStatus status) => doctorsByStatus.FirstOrDefault(x => x.Status == status)?.Count ?? 0;

            // الخطورة متخزّنة كنص، فبنقارن بـ == مش بـ >= في الداتابيز
            var since = DateTime.UtcNow.Date.AddDays(-6);
            var highRiskCases =
                await _db.SkinScans.CountAsync(s => s.CreatedAt >= since && (s.RiskLevel == RiskLevel.High || s.RiskLevel == RiskLevel.Emergency), cancellationToken)
                + await _db.VitalReadings.CountAsync(v => v.RecordedAt >= since && (v.RiskLevel == RiskLevel.High || v.RiskLevel == RiskLevel.Emergency), cancellationToken)
                + await _db.AssistantSessions.CountAsync(s => s.EndedAt >= since && (s.RiskLevel == RiskLevel.High || s.RiskLevel == RiskLevel.Emergency), cancellationToken);

            return new AdminDashboardDto(
                await _db.Patients.CountAsync(cancellationToken),
                doctorsByStatus.Sum(x => x.Count),
                DoctorsWith(DoctorStatus.Pending),
                DoctorsWith(DoctorStatus.Approved),
                DoctorsWith(DoctorStatus.Rejected),
                await _db.SkinScans.CountAsync(cancellationToken),
                await _db.VitalReadings.CountAsync(cancellationToken),
                await _db.AssistantSessions.CountAsync(cancellationToken),
                highRiskCases);
        }

        // GET: api/admin/stats?days=30 (بيانات الرسومات: التسجيلات والفحوصات لكل يوم، توزيع الخطورة، أكتر الحالات)
        [HttpGet("stats")]
        public async Task<ActionResult<AdminStatsDto>> Stats([FromQuery] int days = 30, CancellationToken cancellationToken = default)
        {
            days = Math.Clamp(days, 1, 365);
            var since = DateTime.UtcNow.Date.AddDays(-(days - 1));

            var newPatients = await _db.Users.Where(u => u.Role == UserRole.Patient && u.CreatedAt >= since).Select(u => u.CreatedAt).ToListAsync(cancellationToken);
            var newDoctors = await _db.Users.Where(u => u.Role == UserRole.Doctor && u.CreatedAt >= since).Select(u => u.CreatedAt).ToListAsync(cancellationToken);
            var scans = await _db.SkinScans.Where(s => s.CreatedAt >= since)
                .Select(s => new { s.CreatedAt, s.RiskLevel, s.ConditionName })
                .ToListAsync(cancellationToken);
            var vitals = await _db.VitalReadings.Where(v => v.CreatedAt >= since).Select(v => v.CreatedAt).ToListAsync(cancellationToken);
            var sessions = await _db.AssistantSessions.Where(s => s.CreatedAt >= since).Select(s => s.CreatedAt).ToListAsync(cancellationToken);

            static int CountOn(IEnumerable<DateTime> dates, DateOnly day) => dates.Count(d => DateOnly.FromDateTime(d) == day);

            var firstDay = DateOnly.FromDateTime(since);
            var scanDates = scans.Select(s => s.CreatedAt).ToList();
            var daily = Enumerable.Range(0, days)
                .Select(i => firstDay.AddDays(i))
                .Select(day => new DailyStatsDto(day, CountOn(newPatients, day), CountOn(newDoctors, day),
                    CountOn(scanDates, day), CountOn(vitals, day), CountOn(sessions, day)))
                .ToList();

            var topConditions = scans
                .GroupBy(s => s.ConditionName)
                .Select(g => new ConditionCountDto(g.Key, g.Count()))
                .OrderByDescending(c => c.Count)
                .Take(5)
                .ToList();

            return new AdminStatsDto(days, daily, Mappings.CountByRisk(scans.Select(s => s.RiskLevel)), topConditions);
        }

        // GET: api/admin/doctors?status=Pending (الدكاترة، المستنيين موافقة الأول)
        [HttpGet("doctors")]
        public async Task<ActionResult<List<AdminDoctorDto>>> Doctors([FromQuery] DoctorStatus? status, CancellationToken cancellationToken)
        {
            var query = _db.Doctors.Include(d => d.User).AsQueryable();
            if (status != null)
            {
                query = query.Where(d => d.Status == status);
            }

            var doctors = await query
                .OrderBy(d => d.Status == DoctorStatus.Pending ? 0 : 1)
                .ThenByDescending(d => d.User.CreatedAt)
                .Select(d => new { Doctor = d, PatientCount = d.Patients.Count })
                .ToListAsync(cancellationToken);

            return doctors.Select(x => x.Doctor.ToAdminDto(x.PatientCount)).ToList();
        }

        // GET: api/admin/doctors/5/license (صورة كارنيه الدكتور)
        [HttpGet("doctors/{id:int}/license")]
        public async Task<IActionResult> License(int id, CancellationToken cancellationToken)
        {
            var doctor = await _db.Doctors.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
            if (doctor == null || !_files.Exists(doctor.LicenseImagePath))
            {
                return NotFound();
            }

            return File(_files.OpenRead(doctor.LicenseImagePath), UploadRules.ContentTypeFor(doctor.LicenseImagePath));
        }

        // POST: api/admin/doctors/5/approve (الموافقة على دكتور، وبتتطبّق فورًا من غير ما يعمل دخول تاني)
        [HttpPost("doctors/{id:int}/approve")]
        public async Task<ActionResult<AdminDoctorDto>> Approve(int id, CancellationToken cancellationToken)
        {
            var doctor = await _db.Doctors.Include(d => d.User).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
            if (doctor == null)
            {
                return NotFound();
            }

            doctor.Status = DoctorStatus.Approved;
            doctor.RejectionReason = null;
            doctor.ReviewedAt = DateTime.UtcNow;
            _notifications.Add(doctor.UserId, NotificationTypes.DoctorApproved, "تمت الموافقة على حسابك",
                $"تقدر دلوقتي تتابع مرضاك. الكود اللي المرضى بيتربطوا بيه: {doctor.Code}", doctor.Id);
            await _db.SaveChangesAsync(cancellationToken);

            return doctor.ToAdminDto(await _db.Patients.CountAsync(p => p.DoctorId == id, cancellationToken));
        }

        // POST: api/admin/doctors/5/reject (رفض دكتور مع السبب)
        [HttpPost("doctors/{id:int}/reject")]
        public async Task<ActionResult<AdminDoctorDto>> Reject(int id, RejectDoctorRequest request, CancellationToken cancellationToken)
        {
            var doctor = await _db.Doctors.Include(d => d.User).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
            if (doctor == null)
            {
                return NotFound();
            }

            doctor.Status = DoctorStatus.Rejected;
            doctor.RejectionReason = request.Reason.Trim();
            doctor.ReviewedAt = DateTime.UtcNow;
            _notifications.Add(doctor.UserId, NotificationTypes.DoctorRejected, "تم رفض طلبك",
                $"السبب: {doctor.RejectionReason}", doctor.Id);
            await _db.SaveChangesAsync(cancellationToken);

            return doctor.ToAdminDto(await _db.Patients.CountAsync(p => p.DoctorId == id, cancellationToken));
        }
    }
}
