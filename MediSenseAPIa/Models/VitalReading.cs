namespace MediSenseAPIa.Models
{
    public class VitalReading
    {
        public int Id { get; set; }

        // علاقة كتير:1 مع المريض
        public int PatientId { get; set; }
        public Patient Patient { get; set; } = null!;

        // كل القياسات اختيارية، المريض بيدخّل اللي عنده
        public int? HeartRate { get; set; }          // نبضة في الدقيقة
        public int? SystolicPressure { get; set; }   // الضغط العالي mmHg
        public int? DiastolicPressure { get; set; }  // الضغط الواطي mmHg
        public double? BloodSugar { get; set; }      // السكر mg/dL
        public double? Temperature { get; set; }     // الحرارة °C
        public int? OxygenSaturation { get; set; }   // الأكسجين %

        // ملاحظة المريض، زي "بعد مجهود" أو "حاسس بدوخة"
        public string? Note { get; set; }

        // تقييم الـ AI
        public string Assessment { get; set; } = string.Empty;
        public RiskLevel RiskLevel { get; set; }
        public bool IsUnusualForPatient { get; set; }

        // تنبيه مبكر من تحليل النمط، زي "نسبة الأكسجين بتقل في آخر 6 قراءات"
        public string? TrendAlert { get; set; }
        public string AiResponseJson { get; set; } = string.Empty;

        public DateTime? DoctorNotifiedAt { get; set; }

        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
