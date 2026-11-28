using Microsoft.EntityFrameworkCore;
using MediSenseAPIa.Models;

namespace MediSenseAPIa.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<User> Users => Set<User>();
        public DbSet<Patient> Patients => Set<Patient>();
        public DbSet<Doctor> Doctors => Set<Doctor>();
        public DbSet<EmailOtp> EmailOtps => Set<EmailOtp>();
        public DbSet<SkinScan> SkinScans => Set<SkinScan>();
        public DbSet<VitalReading> VitalReadings => Set<VitalReading>();
        public DbSet<AssistantSession> AssistantSessions => Set<AssistantSession>();
        public DbSet<AssistantMessage> AssistantMessages => Set<AssistantMessage>();
        public DbSet<Notification> Notifications => Set<Notification>();

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            // كل التواريخ بتتخزن وترجع UTC
            configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

            // الـ enums بتتخزن كنص (Patient، High...) عشان تبقى مقروءة في SSMS
            configurationBuilder.Properties<UserRole>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<DoctorStatus>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<RiskLevel>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<SessionStatus>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<MessageSender>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<OtpPurpose>().HaveConversion<string>().HaveMaxLength(30);
            configurationBuilder.Properties<ReviewDecision>().HaveConversion<string>().HaveMaxLength(20);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<User>(user =>
            {
                user.HasIndex(u => u.Email).IsUnique();
                user.HasIndex(u => u.Phone).IsUnique();
                user.Property(u => u.FullName).HasMaxLength(200);
                user.Property(u => u.Email).HasMaxLength(256);
                user.Property(u => u.Phone).HasMaxLength(20);
            });

            modelBuilder.Entity<Patient>(patient =>
            {
                // 1:1 مع User — لو اليوزر اتمسح، بيانات المريض تتمسح معاه
                patient.HasOne(p => p.User)
                    .WithOne(u => u.Patient)
                    .HasForeignKey<Patient>(p => p.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                // كتير:1 مع الدكتور. مش Cascade عشان SQL Server ميرفضش
                // (فيه طريقين من Users لـ Patients: مباشر، وعن طريق Doctors)
                patient.HasOne(p => p.Doctor)
                    .WithMany(d => d.Patients)
                    .HasForeignKey(p => p.DoctorId)
                    .OnDelete(DeleteBehavior.ClientSetNull);

                patient.Property(p => p.Gender).HasMaxLength(20);
                patient.Property(p => p.BloodType).HasMaxLength(3);
            });

            modelBuilder.Entity<Doctor>(doctor =>
            {
                doctor.HasOne(d => d.User)
                    .WithOne(u => u.Doctor)
                    .HasForeignKey<Doctor>(d => d.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                doctor.HasIndex(d => d.Code).IsUnique();
                doctor.Property(d => d.Code).HasMaxLength(10);
                doctor.Property(d => d.Specialty).HasMaxLength(200);
                doctor.Property(d => d.Workplace).HasMaxLength(300);
                doctor.Property(d => d.LicenseNumber).HasMaxLength(100);
                doctor.Property(d => d.LicenseImagePath).HasMaxLength(300);
                doctor.Property(d => d.RejectionReason).HasMaxLength(500);
            });

            modelBuilder.Entity<EmailOtp>(otp =>
            {
                otp.HasIndex(o => o.Email);
                otp.Property(o => o.Email).HasMaxLength(256);
            });

            modelBuilder.Entity<SkinScan>(scan =>
            {
                scan.HasOne(s => s.Patient)
                    .WithMany(p => p.SkinScans)
                    .HasForeignKey(s => s.PatientId)
                    .OnDelete(DeleteBehavior.Cascade);

                scan.HasIndex(s => new { s.PatientId, s.CreatedAt });
                scan.Property(s => s.ImagePath).HasMaxLength(300);
                scan.Property(s => s.GradCamImagePath).HasMaxLength(300);
                scan.Property(s => s.ConditionName).HasMaxLength(200);
                scan.Property(s => s.ConditionNameAr).HasMaxLength(200);
                scan.Property(s => s.Recommendation).HasMaxLength(500);
                scan.Property(s => s.DoctorDiagnosis).HasMaxLength(500);

                // قايمة الحالات المحتملة متخزّنة JSON في عمود واحد
                scan.OwnsMany(s => s.Predictions, prediction => prediction.ToJson());
            });

            modelBuilder.Entity<VitalReading>(vital =>
            {
                vital.HasOne(v => v.Patient)
                    .WithMany(p => p.VitalReadings)
                    .HasForeignKey(v => v.PatientId)
                    .OnDelete(DeleteBehavior.Cascade);

                vital.HasIndex(v => new { v.PatientId, v.RecordedAt });
                vital.Property(v => v.Assessment).HasMaxLength(1000);
                vital.Property(v => v.Note).HasMaxLength(500);
                vital.Property(v => v.TrendAlert).HasMaxLength(500);
            });

            modelBuilder.Entity<AssistantSession>(session =>
            {
                session.HasOne(s => s.Patient)
                    .WithMany(p => p.AssistantSessions)
                    .HasForeignKey(s => s.PatientId)
                    .OnDelete(DeleteBehavior.Cascade);

                session.HasIndex(s => new { s.PatientId, s.CreatedAt });
                session.Property(s => s.Advice).HasMaxLength(1000);
                session.Property(s => s.DoctorDiagnosis).HasMaxLength(500);
            });

            modelBuilder.Entity<AssistantMessage>(message =>
            {
                message.HasOne(m => m.Session)
                    .WithMany(s => s.Messages)
                    .HasForeignKey(m => m.SessionId)
                    .OnDelete(DeleteBehavior.Cascade);

                message.Property(m => m.Content).HasMaxLength(4000);
                message.Property(m => m.AudioPath).HasMaxLength(300);
            });

            modelBuilder.Entity<Notification>(notification =>
            {
                notification.HasOne(n => n.User)
                    .WithMany(u => u.Notifications)
                    .HasForeignKey(n => n.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                notification.HasIndex(n => new { n.UserId, n.IsRead });
                notification.Property(n => n.Type).HasMaxLength(50);
                notification.Property(n => n.Title).HasMaxLength(200);
                notification.Property(n => n.Message).HasMaxLength(1000);
            });
        }
    }
}
