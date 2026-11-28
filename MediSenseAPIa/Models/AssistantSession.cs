namespace MediSenseAPIa.Models
{
    // جلسة مع المساعد الصوتي: المريض بيوصف الأعراض والمساعد بيسأل لحد ما يطلّع تقرير
    public class AssistantSession
    {
        public int Id { get; set; }

        // علاقة كتير:1 مع المريض
        public int PatientId { get; set; }
        public Patient Patient { get; set; } = null!;

        public SessionStatus Status { get; set; } = SessionStatus.Active;

        // بيتملوا لما الجلسة تخلص
        public RiskLevel? RiskLevel { get; set; }
        public List<string> Symptoms { get; set; } = new();
        public string? Advice { get; set; }
        public string? Report { get; set; }
        public string? AiResponseJson { get; set; }
        public DateTime? EndedAt { get; set; }

        public DateTime? DoctorNotifiedAt { get; set; }

        // مراجعة الدكتور: أكّد النتيجة ولا عدّل التشخيص
        public ReviewDecision? ReviewDecision { get; set; }
        public string? DoctorDiagnosis { get; set; }
        public string? DoctorNotes { get; set; }
        public DateTime? ReviewedAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<AssistantMessage> Messages { get; set; } = new List<AssistantMessage>();
    }
}
