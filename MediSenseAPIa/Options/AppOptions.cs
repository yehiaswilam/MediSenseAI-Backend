namespace MediSenseAPIa.Options
{
    // كل قسم هنا بيتقري من قسم بنفس الاسم في appsettings.json
    // الأسرار (مفتاح الـ JWT، باسورد الإيميل، باسورد الأدمن) مش في appsettings،
    // بتتحط بـ dotnet user-secrets على جهازك، وبمتغيرات البيئة على السيرفر

    public class JwtOptions
    {
        public string Issuer { get; set; } = "MediSenseAPI";
        public string Audience { get; set; } = "MediSenseApp";
        public string Key { get; set; } = string.Empty;
        public int ExpiryDays { get; set; } = 7;
    }

    public class SmtpOptions
    {
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string FromEmail { get; set; } = string.Empty;
        public string FromName { get; set; } = "MediSense AI";
    }

    public class AiOptions
    {
        public string BaseUrl { get; set; } = "http://localhost:8000";

        // true = خدمة وهمية جوه الـ API نفسه، لحد ما خدمة Python تجهز
        public bool UseFake { get; set; }

        public int TimeoutSeconds { get; set; } = 30;
    }

    public class StorageOptions
    {
        // فولدر الصور والملفات. برّه wwwroot عشان محدش يفتحها من غير صلاحية
        public string RootPath { get; set; } = "App_Data/uploads";
    }

    public class AdminSeedOptions
    {
        // لو اتحطوا، بيتعمل حساب أدمن أول ما الـ API يشتغل (لو مش موجود)
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string FullName { get; set; } = "MediSense Admin";
    }
}
