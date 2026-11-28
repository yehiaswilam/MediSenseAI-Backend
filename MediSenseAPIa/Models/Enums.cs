namespace MediSenseAPIa.Models
{
    public enum UserRole
    {
        Patient,
        Doctor,
        Admin
    }

    public enum DoctorStatus
    {
        Pending,
        Approved,
        Rejected
    }

    // الترتيب مهم: كل ما الرقم يكبر الخطورة بتزيد، وبنرتّب المرضى على أساسه
    public enum RiskLevel
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Emergency = 3
    }

    public enum SessionStatus
    {
        Active,
        Completed
    }

    public enum MessageSender
    {
        Patient,
        Assistant
    }

    // الكود اتبعت ليه: تأكيد الإيميل ولا تغيير الباسورد
    public enum OtpPurpose
    {
        EmailVerification,
        PasswordReset
    }

    // مراجعة الدكتور لنتيجة الـ AI: أكّدها ولا عدّل التشخيص
    public enum ReviewDecision
    {
        Confirmed,
        Modified
    }
}
