namespace MediSenseAPIa.Models
{
    public class Patient
    {
        public int Id { get; set; }

        // علاقة 1:1 مع User
        public int UserId { get; set; }
        public User User { get; set; } = null!;

        public DateOnly? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        public string? BloodType { get; set; }

        // الأمراض المزمنة كقايمة (زي ["سكر", "ضغط"])، متخزّنة JSON في عمود واحد
        public List<string> ChronicConditions { get; set; } = new();

        // المريض مربوط بدكتور واحد بس (أو مش مربوط خالص) — علاقة كتير:1
        public int? DoctorId { get; set; }
        public Doctor? Doctor { get; set; }
        public DateTime? LinkedAt { get; set; }

        public ICollection<SkinScan> SkinScans { get; set; } = new List<SkinScan>();
        public ICollection<VitalReading> VitalReadings { get; set; } = new List<VitalReading>();
        public ICollection<AssistantSession> AssistantSessions { get; set; } = new List<AssistantSession>();

        public int? AgeOn(DateTime utcNow)
        {
            if (DateOfBirth is not DateOnly dob)
            {
                return null;
            }

            var today = DateOnly.FromDateTime(utcNow);
            var age = today.Year - dob.Year;
            if (dob > today.AddYears(-age))
            {
                age--;
            }

            return age;
        }
    }
}
