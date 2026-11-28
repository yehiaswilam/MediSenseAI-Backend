namespace MediSenseAPIa.Models
{
    public class AssistantMessage
    {
        public int Id { get; set; }

        // علاقة كتير:1 مع الجلسة
        public int SessionId { get; set; }
        public AssistantSession Session { get; set; } = null!;

        public MessageSender Sender { get; set; }

        // لو الرسالة صوتية، ده النص اللي الـ AI طلّعه من الصوت
        public string Content { get; set; } = string.Empty;
        public string? AudioPath { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
