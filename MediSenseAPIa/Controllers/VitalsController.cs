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
    [Route("api/vitals")]
    [Authorize(Roles = nameof(UserRole.Patient))]
    public class VitalsController : AppControllerBase
    {
        private const int HistoryForAi = 10;

        private readonly AppDbContext _db;
        private readonly IAiService _ai;
        private readonly NotificationService _notifications;

        public VitalsController(AppDbContext db, IAiService ai, NotificationService notifications)
        {
            _db = db;
            _ai = ai;
            _notifications = notifications;
        }

        // POST: api/vitals (تسجيل قياس جديد)
        // القياس يتبعت للـ AI (تقييم + تحليل النمط) ← يتحفظ ← الدكتور يتنبّه لو الخطورة عالية أو فيه تنبيه مبكر
        [HttpPost]
        public async Task<ActionResult<VitalReadingDto>> Create(CreateVitalReadingRequest request, CancellationToken cancellationToken)
        {
            if (request.HeartRate == null && request.SystolicPressure == null && request.DiastolicPressure == null
                && request.BloodSugar == null && request.Temperature == null && request.OxygenSaturation == null)
            {
                return Error(StatusCodes.Status400BadRequest, "لازم تدخّل قياس واحد على الأقل.");
            }

            var recordedAt = request.RecordedAt is DateTime value ? AsUtc(value) : DateTime.UtcNow;
            if (recordedAt > DateTime.UtcNow.AddMinutes(5))
            {
                return FieldError(nameof(request.RecordedAt), "وقت القياس مينفعش يكون في المستقبل.");
            }

            var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
            var patient = await _db.Patients
                .Include(p => p.User)
                .Include(p => p.Doctor)
                .FirstAsync(p => p.UserId == CurrentUserId, cancellationToken);

            // آخر قياسات المريض، عشان الـ AI يعرف إذا كان القياس غريب عليه ويحلّل النمط
            var history = await _db.VitalReadings
                .Where(v => v.PatientId == patient.Id)
                .OrderByDescending(v => v.RecordedAt)
                .Take(HistoryForAi)
                .Select(v => new VitalValues(v.HeartRate, v.SystolicPressure, v.DiastolicPressure, v.BloodSugar,
                    v.Temperature, v.OxygenSaturation, v.RecordedAt, v.Note))
                .ToListAsync(cancellationToken);

            var values = new VitalValues(request.HeartRate, request.SystolicPressure, request.DiastolicPressure,
                request.BloodSugar, request.Temperature, request.OxygenSaturation, recordedAt, note);

            var assessment = await _ai.AssessVitalsAsync(
                new VitalsAssessmentRequest(values, history, PatientContext.From(patient)), cancellationToken);

            var reading = new VitalReading
            {
                PatientId = patient.Id,
                HeartRate = request.HeartRate,
                SystolicPressure = request.SystolicPressure,
                DiastolicPressure = request.DiastolicPressure,
                BloodSugar = request.BloodSugar,
                Temperature = request.Temperature,
                OxygenSaturation = request.OxygenSaturation,
                Note = note,
                Assessment = assessment.Assessment,
                RiskLevel = assessment.RiskLevel,
                IsUnusualForPatient = assessment.IsUnusualForPatient,
                TrendAlert = string.IsNullOrWhiteSpace(assessment.TrendAlert) ? null : assessment.TrendAlert.Trim(),
                AiResponseJson = assessment.RawJson,
                RecordedAt = recordedAt,
            };

            _db.VitalReadings.Add(reading);
            await _db.SaveChangesAsync(cancellationToken);

            // الدكتور بيتنبّه لو الخطورة عالية، أو لو فيه تنبيه مبكر من تحليل النمط
            var doctorNotified = _notifications.NotifyDoctorIfHighRisk(patient, reading.RiskLevel, NotificationTypes.HighRiskVitals,
                $"قياسات حيوية خطورتها {NotificationService.RiskText(reading.RiskLevel)}: {reading.Assessment}", reading.Id);

            if (!doctorNotified && reading.TrendAlert != null)
            {
                doctorNotified = _notifications.NotifyDoctor(patient, NotificationTypes.VitalsTrendAlert, "تنبيه مبكر",
                    reading.TrendAlert, reading.Id, reading.RiskLevel);
            }

            // المريض كمان بيشوف التنبيه المبكر
            if (reading.TrendAlert != null)
            {
                var message = doctorNotified
                    ? $"{reading.TrendAlert}. اتبعت تنبيه لدكتورك للمتابعة."
                    : $"{reading.TrendAlert}. اربط حسابك بدكتور عشان يتابعك.";
                _notifications.Add(patient.UserId, NotificationTypes.VitalsEarlyWarning, "تنبيه مبكر", message,
                    reading.Id, patient.Id, reading.RiskLevel);
            }

            if (doctorNotified)
            {
                reading.DoctorNotifiedAt = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync(cancellationToken);
            return StatusCode(StatusCodes.Status201Created, reading.ToDto());
        }

        // GET: api/vitals?days=30 (قياسات المريض في آخر كام يوم، الأحدث الأول)
        [HttpGet]
        public async Task<ActionResult<List<VitalReadingDto>>> GetMine([FromQuery] int days = 30, CancellationToken cancellationToken = default)
        {
            var since = DateTime.UtcNow.Date.AddDays(-(Math.Clamp(days, 1, 365) - 1));

            var readings = await _db.VitalReadings
                .Where(v => v.Patient.UserId == CurrentUserId && v.RecordedAt >= since)
                .OrderByDescending(v => v.RecordedAt)
                .ToListAsync(cancellationToken);

            return readings.Select(v => v.ToDto()).ToList();
        }

        // GET: api/vitals/summary?days=14 (شاشة القياسات الحيوية: آخر قيمة لكل قياس، والتنبيه المبكر، وقراءات الرسم)
        [HttpGet("summary")]
        public async Task<ActionResult<VitalsSummaryDto>> Summary([FromQuery] int days = 14, CancellationToken cancellationToken = default)
        {
            var patientId = await _db.Patients.Where(p => p.UserId == CurrentUserId).Select(p => p.Id).FirstAsync(cancellationToken);
            var since = DateTime.UtcNow.Date.AddDays(-(Math.Clamp(days, 1, 365) - 1));

            // آخر 200 قراءة: منها بنطلّع آخر قيمة لكل نوع قياس (حتى لو أقدم من فترة الرسم)
            var recent = await _db.VitalReadings
                .Where(v => v.PatientId == patientId)
                .OrderByDescending(v => v.RecordedAt)
                .Take(200)
                .ToListAsync(cancellationToken);

            VitalValueDto? Latest(Func<VitalReading, double?> pick)
            {
                var reading = recent.FirstOrDefault(v => pick(v) != null);
                return reading == null ? null : new VitalValueDto(pick(reading)!.Value, reading.RiskLevel, reading.RecordedAt);
            }

            var pressure = recent.FirstOrDefault(v => v.SystolicPressure != null && v.DiastolicPressure != null);
            var trend = recent.FirstOrDefault(v => v.TrendAlert != null && v.RecordedAt >= DateTime.UtcNow.AddDays(-7));

            return new VitalsSummaryDto(
                recent.FirstOrDefault()?.ToDto(),
                Latest(v => v.HeartRate),
                pressure == null ? null : new BloodPressureDto(pressure.SystolicPressure!.Value, pressure.DiastolicPressure!.Value, pressure.RiskLevel, pressure.RecordedAt),
                Latest(v => v.Temperature),
                Latest(v => v.OxygenSaturation),
                Latest(v => v.BloodSugar),
                trend?.TrendAlert,
                trend?.RecordedAt,
                recent.Where(v => v.RecordedAt >= since).Select(v => v.ToDto()).ToList());
        }
    }
}
