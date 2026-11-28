namespace MediSenseAPIa.Models
{
    public class SkinScan
    {
        public int Id { get; set; }

        // علاقة كتير:1 مع المريض
        public int PatientId { get; set; }
        public Patient Patient { get; set; } = null!;

        // الصور على الديسك باسم عشوائي (GUID)، والداتابيز فيها المسار بس
        public string ImagePath { get; set; } = string.Empty;
        public string? GradCamImagePath { get; set; }

        // النتيجة متخزّنة مرتين:
        // 1) أعمدة مهمة (اسم الحالة، الثقة، الخطورة) للبحث والداشبورد
        public string ConditionName { get; set; } = string.Empty;
        public string? ConditionNameAr { get; set; }
        public double Confidence { get; set; }
        public RiskLevel RiskLevel { get; set; }
        public string? Recommendation { get; set; }

        // الحالات المحتملة بنسبها (إكزيما 78%، التهاب جلد 15%...)، متخزّنة JSON
        public List<ConditionPrediction> Predictions { get; set; } = new();

        // 2) رد الـ AI كامل زي ما جه، عشان منضيّعش أي تفاصيل
        public string AiResponseJson { get; set; } = string.Empty;

        // الدكتور اتبعتله تنبيه بالنتيجة (تلقائي لو خطيرة، أو المريض داس "ابعت لدكتورك")
        public DateTime? DoctorNotifiedAt { get; set; }

        // مراجعة الدكتور: أكّد النتيجة ولا عدّل التشخيص
        public ReviewDecision? ReviewDecision { get; set; }
        public string? DoctorDiagnosis { get; set; }
        public string? DoctorNotes { get; set; }
        public DateTime? ReviewedAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class ConditionPrediction
    {
        public string Label { get; set; } = string.Empty;
        public string? LabelAr { get; set; }
        public double Confidence { get; set; }
    }
}
