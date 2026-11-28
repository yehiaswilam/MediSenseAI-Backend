namespace MediSenseAPIa.Models
{
    public class Doctor
    {
        public int Id { get; set; }

        // علاقة 1:1 مع User
        public int UserId { get; set; }
        public User User { get; set; } = null!;

        public string Specialty { get; set; } = string.Empty;
        public string Workplace { get; set; } = string.Empty;
        public string LicenseNumber { get; set; } = string.Empty;

        // صورة الكارنيه متخزّنة على الديسك، والداتابيز فيها المسار بس
        public string LicenseImagePath { get; set; } = string.Empty;

        // الأدمن لازم يوافق على الدكتور قبل ما يقدر يتابع مرضى
        public DoctorStatus Status { get; set; } = DoctorStatus.Pending;
        public string? RejectionReason { get; set; }
        public DateTime? ReviewedAt { get; set; }

        // الكود اللي المريض بيكتبه عشان يتربط بالدكتور، شكله MS-1234
        public string Code { get; set; } = string.Empty;

        public ICollection<Patient> Patients { get; set; } = new List<Patient>();
    }
}
