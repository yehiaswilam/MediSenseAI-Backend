namespace MediSenseAPIa.Models
{
    public class Notification
    {
        public int Id { get; set; }

        // علاقة كتير:1 مع User (التنبيه ممكن يكون لمريض أو دكتور أو أدمن)
        public int UserId { get; set; }
        public User User { get; set; } = null!;

        // نوع التنبيه، زي HighRiskSkinScan أو DoctorApproved
        public string Type { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;

        // رقم الحاجة اللي التنبيه عنها (فحص، قياس، جلسة...) عشان التطبيق يفتحها
        public int? RelatedId { get; set; }

        // المريض اللي التنبيه عنه (عشان زرار "افتح المريض" عند الدكتور)، وخطورته
        public int? PatientId { get; set; }
        public RiskLevel? RiskLevel { get; set; }

        public bool IsRead { get; set; }

        // تنبيهات الدكتور: "تم التعامل" (غير "اتقرا")
        public DateTime? HandledAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
