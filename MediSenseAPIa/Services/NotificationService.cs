using MediSenseAPIa.Data;
using MediSenseAPIa.Models;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Services
{
    // بيضيف التنبيهات لجدول Notifications. اللي بينادي عليه هو اللي بيعمل SaveChanges
    public class NotificationService
    {
        private readonly AppDbContext _db;

        public NotificationService(AppDbContext db)
        {
            _db = db;
        }

        public void Add(int userId, string type, string title, string message, int? relatedId = null,
            int? patientId = null, RiskLevel? risk = null)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = userId,
                Type = type,
                Title = title,
                Message = message,
                RelatedId = relatedId,
                PatientId = patientId,
                RiskLevel = risk,
            });
        }

        // تنبيه لدكتور المريض. بيرجّع false لو المريض مش مربوط بدكتور
        // patient لازم يكون جاي معاه Doctor و User
        public bool NotifyDoctor(Patient patient, string type, string title, string message, int relatedId, RiskLevel? risk)
        {
            if (patient.Doctor == null)
            {
                return false;
            }

            Add(patient.Doctor.UserId, type, title, $"{patient.User.FullName}: {message}", relatedId, patient.Id, risk);
            return true;
        }

        // بعد أي فحص أو قياس أو جلسة: لو الخطورة عالية أو طارئة، دكتور المريض بيتنبّه تلقائي
        public bool NotifyDoctorIfHighRisk(Patient patient, RiskLevel risk, string type, string what, int relatedId)
        {
            if (risk < RiskLevel.High)
            {
                return false;
            }

            var title = risk == RiskLevel.Emergency ? "حالة طارئة" : "حالة خطورتها عالية";
            return NotifyDoctor(patient, type, title, what, relatedId, risk);
        }

        public static string RiskText(RiskLevel risk) => risk switch
        {
            RiskLevel.Low => "منخفضة",
            RiskLevel.Medium => "متوسطة",
            RiskLevel.High => "عالية",
            RiskLevel.Emergency => "طارئة",
            _ => risk.ToString(),
        };

        public async Task NotifyAdminsAsync(string type, string title, string message, int? relatedId, CancellationToken cancellationToken)
        {
            var adminIds = await _db.Users
                .Where(u => u.Role == UserRole.Admin)
                .Select(u => u.Id)
                .ToListAsync(cancellationToken);

            foreach (var adminId in adminIds)
            {
                Add(adminId, type, title, message, relatedId);
            }
        }
    }

    public static class NotificationTypes
    {
        // تنبيهات بتوصل للدكتور (وبتظهر في شاشة "التنبيهات" عنده)
        public const string HighRiskSkinScan = "HighRiskSkinScan";
        public const string HighRiskVitals = "HighRiskVitals";
        public const string VitalsTrendAlert = "VitalsTrendAlert";
        public const string HighRiskAssistantSession = "HighRiskAssistantSession";
        public const string SkinScanShared = "SkinScanShared";
        public const string AssistantSessionShared = "AssistantSessionShared";

        public static readonly string[] DoctorAlerts =
        {
            HighRiskSkinScan, HighRiskVitals, VitalsTrendAlert, HighRiskAssistantSession, SkinScanShared, AssistantSessionShared,
        };

        // تنبيهات تانية
        public const string PatientLinked = "PatientLinked";
        public const string PatientUnlinked = "PatientUnlinked";
        public const string VitalsEarlyWarning = "VitalsEarlyWarning";
        public const string SkinScanReviewed = "SkinScanReviewed";
        public const string AssistantSessionReviewed = "AssistantSessionReviewed";
        public const string DoctorMessage = "DoctorMessage";
        public const string DoctorPendingApproval = "DoctorPendingApproval";
        public const string DoctorApproved = "DoctorApproved";
        public const string DoctorRejected = "DoctorRejected";
    }
}
