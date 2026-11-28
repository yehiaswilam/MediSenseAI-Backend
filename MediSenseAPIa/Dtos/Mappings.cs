using System.Globalization;
using System.Text.Json;
using MediSenseAPIa.Models;

namespace MediSenseAPIa.Dtos
{
    // تحويل الـ entities لـ DTOs. مش بنرجّع الـ entities نفسها أبدًا،
    // عشان ميطلعش PasswordHash أو مسارات الملفات اللي على الديسك
    public static class Mappings
    {
        public static UserDto ToDto(this User user) =>
            new(user.Id, user.FullName, user.Email, user.Phone, user.Role);

        // لازم الدكتور يكون جاي معاه User
        public static DoctorSummaryDto ToSummaryDto(this Doctor doctor) =>
            new(doctor.Id, doctor.User.FullName, doctor.Specialty, doctor.Workplace, doctor.Code);

        // لازم المريض يكون جاي معاه User، و Doctor.User لو مربوط بدكتور
        public static PatientProfileDto ToProfileDto(this Patient patient) =>
            new(patient.Id, patient.User.FullName, patient.User.Email, patient.User.Phone, patient.DateOfBirth,
                patient.AgeOn(DateTime.UtcNow), patient.Gender, patient.BloodType, patient.ChronicConditions,
                patient.Doctor?.ToSummaryDto(), patient.LinkedAt);

        public static SkinScanDto ToDto(this SkinScan scan) =>
            new(scan.Id, scan.PatientId, scan.ConditionName, scan.ConditionNameAr, scan.Confidence, scan.RiskLevel,
                (scan.Predictions ?? new List<ConditionPrediction>())
                    .Select(p => new ConditionPredictionDto(p.Label, p.LabelAr, p.Confidence)).ToList(),
                scan.Recommendation,
                $"/api/skin/scans/{scan.Id}/image",
                scan.GradCamImagePath == null ? null : $"/api/skin/scans/{scan.Id}/image?kind=gradcam",
                scan.DoctorNotifiedAt, scan.ReviewDecision, scan.DoctorDiagnosis, scan.DoctorNotes, scan.ReviewedAt,
                scan.CreatedAt, ParseJson(scan.AiResponseJson));

        public static VitalReadingDto ToDto(this VitalReading reading) =>
            new(reading.Id, reading.PatientId, reading.HeartRate, reading.SystolicPressure, reading.DiastolicPressure,
                reading.BloodSugar, reading.Temperature, reading.OxygenSaturation, reading.Note, reading.Assessment,
                reading.RiskLevel, reading.IsUnusualForPatient, reading.TrendAlert, reading.DoctorNotifiedAt, reading.RecordedAt);

        public static AssistantMessageDto ToDto(this AssistantMessage message) =>
            new(message.Id, message.Sender, message.Content, message.AudioPath != null, message.CreatedAt);

        // لازم الجلسة تكون جاية معاها Messages
        public static AssistantSessionDto ToDto(this AssistantSession session) =>
            new(session.Id, session.PatientId, session.Status, session.RiskLevel, session.Symptoms, session.Advice,
                session.Report, session.DoctorNotifiedAt, session.ReviewDecision, session.DoctorDiagnosis, session.DoctorNotes,
                session.ReviewedAt, session.CreatedAt, session.EndedAt,
                session.Messages.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Select(m => m.ToDto()).ToList());

        public static NotificationDto ToDto(this Notification notification) =>
            new(notification.Id, notification.Type, notification.Title, notification.Message, notification.RelatedId,
                notification.PatientId, notification.RiskLevel, notification.IsRead, notification.HandledAt, notification.CreatedAt);

        // لازم الدكتور يكون جاي معاه User
        public static DoctorMeDto ToMeDto(this Doctor doctor, int patientCount) =>
            new(doctor.Id, doctor.User.FullName, doctor.User.Email, doctor.User.Phone, doctor.Specialty, doctor.Workplace,
                doctor.LicenseNumber, doctor.Code, doctor.Status, doctor.RejectionReason, patientCount);

        // لازم الدكتور يكون جاي معاه User
        public static AdminDoctorDto ToAdminDto(this Doctor doctor, int patientCount) =>
            new(doctor.Id, doctor.User.FullName, doctor.User.Email, doctor.User.Phone, doctor.User.EmailConfirmed,
                doctor.Specialty, doctor.Workplace, doctor.LicenseNumber, doctor.Code, doctor.Status, doctor.RejectionReason,
                doctor.User.CreatedAt, doctor.ReviewedAt, patientCount, $"/api/admin/doctors/{doctor.Id}/license");

        // ---------- عناوين قصيرة للقوايم (نتايجي، ومرضى الدكتور) ----------

        public static string Percent(double confidence) =>
            Math.Round(confidence * 100).ToString(CultureInfo.InvariantCulture) + "%";

        // "إكزيما 78%"
        public static string SkinSummary(string conditionName, string? conditionNameAr, double confidence) =>
            $"{conditionNameAr ?? conditionName} {Percent(confidence)}";

        // "الضغط 128/84 · النبض 88"
        public static string VitalsSummary(VitalReading reading)
        {
            var parts = new List<string>();
            if (reading.SystolicPressure != null && reading.DiastolicPressure != null)
            {
                parts.Add($"الضغط {reading.SystolicPressure}/{reading.DiastolicPressure}");
            }

            if (reading.HeartRate != null) parts.Add($"النبض {reading.HeartRate}");
            if (reading.OxygenSaturation != null) parts.Add($"الأكسجين {reading.OxygenSaturation}%");
            if (reading.Temperature != null) parts.Add($"الحرارة {reading.Temperature.Value.ToString(CultureInfo.InvariantCulture)}");
            if (reading.BloodSugar != null) parts.Add($"السكر {reading.BloodSugar.Value.ToString(CultureInfo.InvariantCulture)}");
            return parts.Count == 0 ? "قياس" : string.Join(" · ", parts);
        }

        // "صداع وسخونية وكحة"
        public static string VoiceSummary(IReadOnlyCollection<string> symptoms) =>
            symptoms.Count == 0 ? "تحليل أعراض بالصوت" : string.Join("، ", symptoms.Where(s => !s.StartsWith("من ")));

        // عدد الحالات لكل مستوى خطورة، والمستويات اللي ملهاش حالات بتطلع بصفر
        public static Dictionary<RiskLevel, int> CountByRisk(IEnumerable<RiskLevel> risks)
        {
            var counts = Enum.GetValues<RiskLevel>().ToDictionary(level => level, _ => 0);
            foreach (var risk in risks)
            {
                counts[risk]++;
            }

            return counts;
        }

        // بيجمّع القياسات باليوم (GroupBy) ويطلّع متوسط كل قياس في اليوم
        public static List<VitalsDailyAverageDto> DailyAverages(IEnumerable<VitalReading> readings) =>
            readings
                .GroupBy(v => DateOnly.FromDateTime(v.RecordedAt))
                .OrderBy(day => day.Key)
                .Select(day => new VitalsDailyAverageDto(
                    day.Key,
                    day.Count(),
                    Average(day, v => v.HeartRate),
                    Average(day, v => v.SystolicPressure),
                    Average(day, v => v.DiastolicPressure),
                    Average(day, v => v.BloodSugar),
                    Average(day, v => v.Temperature),
                    Average(day, v => v.OxygenSaturation)))
                .ToList();

        private static double? Average(IEnumerable<VitalReading> readings, Func<VitalReading, double?> selector)
        {
            var average = readings.Average(selector);
            return average == null ? null : Math.Round(average.Value, 1);
        }

        private static JsonElement? ParseJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                using var document = JsonDocument.Parse(json);
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
