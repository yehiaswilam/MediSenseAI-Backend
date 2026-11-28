namespace MediSenseAPIa.Models
{
    // الجدول الأساسي: كل مريض أو دكتور أو أدمن ليه صف هنا
    public class User
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;

        // موبايل مصري بصيغة 01xxxxxxxxx. المستخدم يقدر يدخل بيه أو بالإيميل (الأدمن ملهوش)
        public string? Phone { get; set; }

        // وقت ما المريض وافق على الشروط (إن بياناته الصحية يشوفها دكتوره بس)
        public DateTime? AcceptedTermsAt { get; set; }

        // الباسورد نفسه مش متخزّن، متخزّن الـ hash بتاعه بس
        public string PasswordHash { get; set; } = string.Empty;

        public UserRole Role { get; set; }
        public bool EmailConfirmed { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // علاقة 1:1 — اليوزر يا إما مريض يا إما دكتور (الأدمن ملهوش الاتنين)
        public Patient? Patient { get; set; }
        public Doctor? Doctor { get; set; }

        public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
    }
}
