using MediSenseAPIa.Authorization;
using MediSenseAPIa.Data;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Controllers
{
    // كل طلب من الدكتور بيتفلتر برقم الدكتور اللي عامل دخول،
    // فميقدرش يشوف أو يراجع حاجة لمريض مش بتاعه (بيرجعله 404)
    [Route("api/doctor")]
    public class DoctorController : AppControllerBase
    {
        private static readonly string[] AlertStatuses = { "open", "critical", "handled", "all" };

        private readonly AppDbContext _db;
        private readonly NotificationService _notifications;

        public DoctorController(AppDbContext db, NotificationService notifications)
        {
            _db = db;
            _notifications = notifications;
        }

        // GET: api/doctor/me — Roles بس مش ApprovedDoctor،
        // عشان الدكتور يقدر يشوف حالة طلبه (مستني / متوافق عليه / مرفوض وسبب الرفض)
        [HttpGet("me")]
        [Authorize(Roles = nameof(UserRole.Doctor))]
        public async Task<ActionResult<DoctorMeDto>> Me(CancellationToken cancellationToken)
        {
            var doctor = await _db.Doctors.Include(d => d.User).FirstOrDefaultAsync(d => d.UserId == CurrentUserId, cancellationToken);
            if (doctor == null)
            {
                return NotFound();
            }

            var patientCount = await _db.Patients.CountAsync(p => p.DoctorId == doctor.Id, cancellationToken);
            return doctor.ToMeDto(patientCount);
        }

        // GET: api/doctor/dashboard (أرقام الرئيسية ورسومات آخر 7 أيام)
        [HttpGet("dashboard")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<ActionResult<DoctorDashboardDto>> Dashboard(CancellationToken cancellationToken)
        {
            var doctorId = await CurrentDoctorIdAsync(cancellationToken);
            var events = await RiskEventsSinceAsync(doctorId, DateTime.UtcNow.Date.AddDays(-6), cancellationToken);

            var totalPatients = await _db.Patients.CountAsync(p => p.DoctorId == doctorId, cancellationToken);
            var pendingScans = await _db.SkinScans.CountAsync(s => s.Patient.DoctorId == doctorId && s.ReviewedAt == null, cancellationToken);
            var pendingSessions = await _db.AssistantSessions.CountAsync(
                s => s.Patient.DoctorId == doctorId && s.Status == SessionStatus.Completed && s.ReviewedAt == null, cancellationToken);
            var unread = await _db.Notifications.CountAsync(n => n.UserId == CurrentUserId && !n.IsRead, cancellationToken);
            var openAlerts = await MyAlerts().CountAsync(n => n.HandledAt == null, cancellationToken);

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var activity = Enumerable.Range(0, 7)
                .Select(i => today.AddDays(i - 6))
                .Select(day => new CountByDateDto(day, events.Count(e => DateOnly.FromDateTime(e.At) == day)))
                .ToList();

            return new DoctorDashboardDto(
                totalPatients,
                activity[^1].Count,
                openAlerts,
                events.Where(e => e.Risk >= RiskLevel.High).Select(e => e.PatientId).Distinct().Count(),
                pendingScans,
                pendingSessions,
                unread,
                Mappings.CountByRisk(events.Select(e => e.Risk)),
                activity);
        }

        // GET: api/doctor/patients (مرضى الدكتور، الأخطر في آخر 7 أيام الأول، مع سبب المتابعة)
        [HttpGet("patients")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<ActionResult<List<DoctorPatientListItemDto>>> Patients(CancellationToken cancellationToken)
        {
            var doctorId = await CurrentDoctorIdAsync(cancellationToken);
            var patients = await _db.Patients
                .Include(p => p.User)
                .Where(p => p.DoctorId == doctorId)
                .ToListAsync(cancellationToken);

            // أهم حدث لكل مريض: الأخطر، ولو متساويين الأحدث
            var events = await RiskEventsSinceAsync(doctorId, DateTime.UtcNow.Date.AddDays(-6), cancellationToken);
            var topEvent = events
                .GroupBy(e => e.PatientId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Risk).ThenByDescending(e => e.At).First());
            var needsReview = await PatientsNeedingReviewAsync(doctorId, cancellationToken);
            var lastActivity = await LastActivityAsync(doctorId, cancellationToken);

            var now = DateTime.UtcNow;
            return patients
                .Select(p =>
                {
                    var top = topEvent.GetValueOrDefault(p.Id);
                    return new DoctorPatientListItemDto(
                        p.Id,
                        p.User.FullName,
                        p.AgeOn(now),
                        p.Gender,
                        p.ChronicConditions,
                        p.LinkedAt,
                        top?.Risk,
                        top?.Summary,
                        top?.At,
                        needsReview.Contains(p.Id),
                        lastActivity.TryGetValue(p.Id, out var last) ? last : null);
                })
                .OrderByDescending(p => p.HighestRiskLast7Days)
                .ThenByDescending(p => p.NeedsReview)
                .ThenByDescending(p => p.LastActivityAt)
                .ToList();
        }

        // GET: api/doctor/patients/5 (ملف مريض كامل: الفحوصات، القياسات ومتوسطها باليوم، الجلسات)
        [HttpGet("patients/{id:int}")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<ActionResult<DoctorPatientDetailDto>> PatientDetail(int id, CancellationToken cancellationToken)
        {
            var doctorId = await CurrentDoctorIdAsync(cancellationToken);
            var patient = await _db.Patients
                .Include(p => p.User)
                .Include(p => p.Doctor).ThenInclude(d => d!.User)
                .FirstOrDefaultAsync(p => p.Id == id && p.DoctorId == doctorId, cancellationToken);

            if (patient == null)
            {
                return NotFound();
            }

            var scans = await _db.SkinScans
                .Where(s => s.PatientId == id)
                .OrderByDescending(s => s.CreatedAt)
                .Take(20)
                .ToListAsync(cancellationToken);

            var since = DateTime.UtcNow.Date.AddDays(-29);
            var vitals = await _db.VitalReadings
                .Where(v => v.PatientId == id && v.RecordedAt >= since)
                .OrderByDescending(v => v.RecordedAt)
                .ToListAsync(cancellationToken);

            var sessions = await _db.AssistantSessions
                .Where(s => s.PatientId == id)
                .OrderByDescending(s => s.CreatedAt)
                .Take(20)
                .Select(s => new AssistantSessionSummaryDto(s.Id, s.PatientId, s.Status, s.RiskLevel, s.Symptoms, s.Messages.Count,
                    s.CreatedAt, s.EndedAt, s.ReviewedAt))
                .ToListAsync(cancellationToken);

            return new DoctorPatientDetailDto(
                patient.ToProfileDto(),
                scans.Select(s => s.ToDto()).ToList(),
                vitals.Select(v => v.ToDto()).ToList(),
                Mappings.DailyAverages(vitals),
                sessions);
        }

        // POST: api/doctor/patients/5/messages (رسالة أو نصيحة للمريض، بتوصله كتنبيه)
        [HttpPost("patients/{id:int}/messages")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<ActionResult<NotificationDto>> SendMessage(int id, DoctorMessageRequest request, CancellationToken cancellationToken)
        {
            var doctorId = await CurrentDoctorIdAsync(cancellationToken);
            var patient = await _db.Patients.FirstOrDefaultAsync(p => p.Id == id && p.DoctorId == doctorId, cancellationToken);
            if (patient == null)
            {
                return NotFound();
            }

            var doctorName = await _db.Users.Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstAsync(cancellationToken);
            var message = new Notification
            {
                UserId = patient.UserId,
                Type = NotificationTypes.DoctorMessage,
                Title = $"رسالة من د. {doctorName}",
                Message = request.Text.Trim(),
                PatientId = patient.Id,
            };
            _db.Notifications.Add(message);
            await _db.SaveChangesAsync(cancellationToken);

            return StatusCode(StatusCodes.Status201Created, message.ToDto());
        }

        // GET: api/doctor/assistant-sessions/5 (الجلسة كاملة بالرسايل والتقرير، عشان الدكتور يراجعها)
        [HttpGet("assistant-sessions/{id:int}")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<ActionResult<AssistantSessionDto>> AssistantSession(int id, CancellationToken cancellationToken)
        {
            var doctorId = await CurrentDoctorIdAsync(cancellationToken);
            var session = await _db.AssistantSessions
                .Include(s => s.Messages)
                .FirstOrDefaultAsync(s => s.Id == id && s.Patient.DoctorId == doctorId, cancellationToken);

            return session == null ? NotFound() : session.ToDto();
        }

        // POST: api/doctor/skin-scans/5/review ("تأكيد النتيجة" أو "تعديل التشخيص")
        [HttpPost("skin-scans/{id:int}/review")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<ActionResult<SkinScanDto>> ReviewSkinScan(int id, ReviewRequest request, CancellationToken cancellationToken)
        {
            var invalid = ValidateReview(request);
            if (invalid != null)
            {
                return invalid;
            }

            var doctorId = await CurrentDoctorIdAsync(cancellationToken);
            var scan = await _db.SkinScans
                .Include(s => s.Patient)
                .FirstOrDefaultAsync(s => s.Id == id && s.Patient.DoctorId == doctorId, cancellationToken);

            if (scan == null)
            {
                return NotFound();
            }

            ApplyReview(request, decision => scan.ReviewDecision = decision, diagnosis => scan.DoctorDiagnosis = diagnosis,
                notes => scan.DoctorNotes = notes);
            scan.ReviewedAt = DateTime.UtcNow;

            _notifications.Add(scan.Patient.UserId, NotificationTypes.SkinScanReviewed, "دكتورك ردّ على فحص الجلد",
                ReviewMessageForPatient(request, "الدكتور أكّد النتيجة."), scan.Id, scan.PatientId, scan.RiskLevel);
            await _db.SaveChangesAsync(cancellationToken);

            // التنبيهات اللي كانت عن الفحص ده بتتعلّم "تم التعامل"
            await MarkAlertsHandledAsync(scan.Id, new[] { NotificationTypes.HighRiskSkinScan, NotificationTypes.SkinScanShared }, cancellationToken);
            return scan.ToDto();
        }

        // POST: api/doctor/assistant-sessions/5/review ("تأكيد النتيجة" أو "تعديل التشخيص")
        [HttpPost("assistant-sessions/{id:int}/review")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<ActionResult<AssistantSessionDto>> ReviewAssistantSession(int id, ReviewRequest request, CancellationToken cancellationToken)
        {
            var invalid = ValidateReview(request);
            if (invalid != null)
            {
                return invalid;
            }

            var doctorId = await CurrentDoctorIdAsync(cancellationToken);
            var session = await _db.AssistantSessions
                .Include(s => s.Messages)
                .Include(s => s.Patient)
                .FirstOrDefaultAsync(s => s.Id == id && s.Patient.DoctorId == doctorId, cancellationToken);

            if (session == null)
            {
                return NotFound();
            }

            if (session.Status != SessionStatus.Completed)
            {
                return Error(StatusCodes.Status409Conflict, "الجلسة لسه مخلصتش، استنى النتيجة الأول.");
            }

            ApplyReview(request, decision => session.ReviewDecision = decision, diagnosis => session.DoctorDiagnosis = diagnosis,
                notes => session.DoctorNotes = notes);
            session.ReviewedAt = DateTime.UtcNow;

            _notifications.Add(session.Patient.UserId, NotificationTypes.AssistantSessionReviewed, "دكتورك راجع تحليل الأعراض",
                ReviewMessageForPatient(request, "النتيجة اتحفظت في سجلك."), session.Id, session.PatientId, session.RiskLevel);
            await _db.SaveChangesAsync(cancellationToken);

            await MarkAlertsHandledAsync(session.Id,
                new[] { NotificationTypes.HighRiskAssistantSession, NotificationTypes.AssistantSessionShared }, cancellationToken);
            return session.ToDto();
        }

        // GET: api/doctor/alerts?status=open|critical|handled|all (شاشة "التنبيهات": مفتوحة، حرجة، اتعاملت معاها)
        [HttpGet("alerts")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<ActionResult<List<DoctorAlertDto>>> Alerts([FromQuery] string status = "open", CancellationToken cancellationToken = default)
        {
            status = status.Trim().ToLowerInvariant();
            if (!AlertStatuses.Contains(status))
            {
                return FieldError(nameof(status), "الحالة لازم تكون open أو critical أو handled أو all.");
            }

            // الخطورة متخزّنة كنص، فبنقارن بـ == مش بـ >= في الداتابيز
            var query = status switch
            {
                "open" => MyAlerts().Where(n => n.HandledAt == null),
                "critical" => MyAlerts().Where(n => n.HandledAt == null
                                                    && (n.RiskLevel == RiskLevel.High || n.RiskLevel == RiskLevel.Emergency)),
                "handled" => MyAlerts().Where(n => n.HandledAt != null),
                _ => MyAlerts(),
            };

            var alerts = await query
                .OrderByDescending(n => n.CreatedAt)
                .ThenByDescending(n => n.Id)
                .Take(100)
                .ToListAsync(cancellationToken);

            var patientIds = alerts.Where(n => n.PatientId != null).Select(n => n.PatientId!.Value).Distinct().ToList();
            var names = await _db.Patients
                .Where(p => patientIds.Contains(p.Id))
                .Select(p => new { p.Id, p.User.FullName })
                .ToDictionaryAsync(p => p.Id, p => p.FullName, cancellationToken);

            return alerts
                .Select(n => new DoctorAlertDto(n.Id, n.PatientId,
                    n.PatientId is int patientId && names.TryGetValue(patientId, out var name) ? name : null,
                    n.Type, n.Title, n.Message, n.RiskLevel, n.RelatedId, n.CreatedAt, n.HandledAt))
                .ToList();
        }

        // POST: api/doctor/alerts/5/handle (زرار "تم التعامل")
        [HttpPost("alerts/{id:int}/handle")]
        [Authorize(Policy = Policies.ApprovedDoctor)]
        public async Task<IActionResult> HandleAlert(int id, CancellationToken cancellationToken)
        {
            var alert = await MyAlerts().FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
            if (alert == null)
            {
                return NotFound();
            }

            alert.HandledAt ??= DateTime.UtcNow;
            alert.IsRead = true;
            await _db.SaveChangesAsync(cancellationToken);
            return NoContent();
        }

        private IQueryable<Notification> MyAlerts()
        {
            return _db.Notifications.Where(n => n.UserId == CurrentUserId && NotificationTypes.DoctorAlerts.Contains(n.Type));
        }

        private async Task MarkAlertsHandledAsync(int relatedId, string[] types, CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            await MyAlerts()
                .Where(n => n.RelatedId == relatedId && types.Contains(n.Type) && n.HandledAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(n => n.HandledAt, now)
                    .SetProperty(n => n.IsRead, true), cancellationToken);
        }

        private ActionResult? ValidateReview(ReviewRequest request)
        {
            if (request.Decision == ReviewDecision.Modified && string.IsNullOrWhiteSpace(request.Diagnosis))
            {
                return FieldError(nameof(request.Diagnosis), "اكتب التشخيص بعد التعديل.");
            }

            return null;
        }

        private static void ApplyReview(ReviewRequest request, Action<ReviewDecision> setDecision, Action<string?> setDiagnosis, Action<string?> setNotes)
        {
            setDecision(request.Decision!.Value);
            setDiagnosis(request.Decision == ReviewDecision.Modified ? request.Diagnosis!.Trim() : null);
            setNotes(string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim());
        }

        // الرسالة اللي بتوصل للمريض: ملاحظة الدكتور لو كتب، وإلا التشخيص المعدّل أو جملة جاهزة
        private static string ReviewMessageForPatient(ReviewRequest request, string confirmedMessage)
        {
            if (!string.IsNullOrWhiteSpace(request.Notes))
            {
                return $"\"{request.Notes.Trim()}\"";
            }

            return request.Decision == ReviewDecision.Modified
                ? $"الدكتور عدّل التشخيص: {request.Diagnosis!.Trim()}"
                : confirmedMessage;
        }

        private Task<int> CurrentDoctorIdAsync(CancellationToken cancellationToken)
        {
            return _db.Doctors.Where(d => d.UserId == CurrentUserId).Select(d => d.Id).FirstAsync(cancellationToken);
        }

        private record RiskEvent(int PatientId, RiskLevel Risk, DateTime At, string Summary);

        // كل الفحوصات والقياسات والجلسات بتاعة مرضى الدكتور من تاريخ معيّن، مع خطورة كل واحدة وملخص قصير.
        // الترتيب بالخطورة بيتعمل هنا في الذاكرة، لأن الخطورة متخزّنة كنص في الداتابيز
        private async Task<List<RiskEvent>> RiskEventsSinceAsync(int doctorId, DateTime since, CancellationToken cancellationToken)
        {
            var scans = await _db.SkinScans
                .Where(s => s.Patient.DoctorId == doctorId && s.CreatedAt >= since)
                .Select(s => new { s.PatientId, s.RiskLevel, s.CreatedAt, s.ConditionName, s.ConditionNameAr, s.Confidence })
                .ToListAsync(cancellationToken);

            var vitals = await _db.VitalReadings
                .Where(v => v.Patient.DoctorId == doctorId && v.RecordedAt >= since)
                .ToListAsync(cancellationToken);

            var sessions = await _db.AssistantSessions
                .Where(s => s.Patient.DoctorId == doctorId && s.RiskLevel != null && s.EndedAt >= since)
                .Select(s => new { s.PatientId, Risk = s.RiskLevel!.Value, At = s.EndedAt!.Value, s.Symptoms })
                .ToListAsync(cancellationToken);

            return scans
                .Select(s => new RiskEvent(s.PatientId, s.RiskLevel, s.CreatedAt,
                    Mappings.SkinSummary(s.ConditionName, s.ConditionNameAr, s.Confidence)))
                .Concat(vitals.Select(v => new RiskEvent(v.PatientId, v.RiskLevel, v.RecordedAt, v.TrendAlert ?? Mappings.VitalsSummary(v))))
                .Concat(sessions.Select(s => new RiskEvent(s.PatientId, s.Risk, s.At, Mappings.VoiceSummary(s.Symptoms) + " (صوت)")))
                .ToList();
        }

        // المرضى اللي عندهم نتايج AI لسه الدكتور ماراجعهاش
        private async Task<HashSet<int>> PatientsNeedingReviewAsync(int doctorId, CancellationToken cancellationToken)
        {
            var fromScans = await _db.SkinScans
                .Where(s => s.Patient.DoctorId == doctorId && s.ReviewedAt == null)
                .Select(s => s.PatientId)
                .Distinct()
                .ToListAsync(cancellationToken);

            var fromSessions = await _db.AssistantSessions
                .Where(s => s.Patient.DoctorId == doctorId && s.Status == SessionStatus.Completed && s.ReviewedAt == null)
                .Select(s => s.PatientId)
                .Distinct()
                .ToListAsync(cancellationToken);

            return fromScans.Concat(fromSessions).ToHashSet();
        }

        // آخر نشاط لكل مريض (GroupBy في الداتابيز على كل جدول، وبعدين بناخد الأحدث)
        private async Task<Dictionary<int, DateTime>> LastActivityAsync(int doctorId, CancellationToken cancellationToken)
        {
            var scans = await _db.SkinScans
                .Where(s => s.Patient.DoctorId == doctorId)
                .GroupBy(s => s.PatientId)
                .Select(g => new { PatientId = g.Key, Last = g.Max(s => s.CreatedAt) })
                .ToListAsync(cancellationToken);

            var vitals = await _db.VitalReadings
                .Where(v => v.Patient.DoctorId == doctorId)
                .GroupBy(v => v.PatientId)
                .Select(g => new { PatientId = g.Key, Last = g.Max(v => v.RecordedAt) })
                .ToListAsync(cancellationToken);

            var sessions = await _db.AssistantSessions
                .Where(s => s.Patient.DoctorId == doctorId)
                .GroupBy(s => s.PatientId)
                .Select(g => new { PatientId = g.Key, Last = g.Max(s => s.CreatedAt) })
                .ToListAsync(cancellationToken);

            return scans.Concat(vitals).Concat(sessions)
                .GroupBy(x => x.PatientId)
                .ToDictionary(g => g.Key, g => g.Max(x => x.Last));
        }
    }
}
