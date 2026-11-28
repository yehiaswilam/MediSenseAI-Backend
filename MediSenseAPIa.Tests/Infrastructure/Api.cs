using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediSenseAPIa.Dtos;

namespace MediSenseAPIa.Tests.Infrastructure;

// اختصارات للحاجات اللي كل الاختبارات بتعملها: تسجيل، تأكيد، دخول، رفع صورة...
public static class Api
{
    public const string PatientPassword = "Patient-Pass-1";
    public const string DoctorPassword = "Doctor-Pass-1";

    private static int _phoneCounter = Random.Shared.Next(10_000_000, 80_000_000);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // صورة PNG حقيقية 1×1
    public static readonly byte[] TinyPng =
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    public static string UniqueEmail(string prefix) => $"{prefix}-{Guid.NewGuid():N}@test.local";

    // رقم موبايل مصري مختلف لكل مستخدم
    public static string UniquePhone() => "010" + Interlocked.Increment(ref _phoneCounter).ToString("D8");

    public static object PatientBody(string email, string phone, string name = "Test Patient") => new
    {
        fullName = name,
        email,
        phone,
        password = PatientPassword,
        gender = "Male",
        dateOfBirth = "1990-05-01",
        bloodType = "O+",
        chronicConditions = new[] { "ضغط" },
        acceptTerms = true,
    };

    public static HttpClient Authed(this MediSenseFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<T> ReadAs<T>(this HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public static Task<T?> GetAs<T>(this HttpClient client, string url) => client.GetFromJsonAsync<T>(url, Json);

    public static async Task<string> RegisterPatientAsync(this MediSenseFactory factory, string email, string name = "Test Patient",
        string? phone = null)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register/patient", PatientBody(email, phone ?? UniquePhone(), name));
        response.EnsureSuccessStatusCode();
        return await VerifyAsync(factory, client, email);
    }

    public static async Task<(string Token, int DoctorId, string Code)> RegisterDoctorAsync(this MediSenseFactory factory, string email)
    {
        var client = factory.CreateClient();
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Dr Test"), "FullName" },
            { new StringContent(email), "Email" },
            { new StringContent(UniquePhone()), "Phone" },
            { new StringContent(DoctorPassword), "Password" },
            { new StringContent("Dermatology"), "Specialty" },
            { new StringContent("Test Clinic"), "Workplace" },
            { new StringContent("LIC-123"), "LicenseNumber" },
            { ImageContent(TinyPng, "image/png"), "LicenseImage", "license.png" },
        };

        var response = await client.PostAsync("/api/auth/register/doctor", form);
        response.EnsureSuccessStatusCode();

        var token = await VerifyAsync(factory, client, email);
        var me = await factory.Authed(token).GetAs<DoctorMeDto>("/api/doctor/me");
        return (token, me!.Id, me.Code);
    }

    public static async Task<(string Token, int DoctorId, string Code)> RegisterApprovedDoctorAsync(this MediSenseFactory factory, string email)
    {
        var doctor = await factory.RegisterDoctorAsync(email);
        var admin = await factory.LoginAdminAsync();
        (await factory.Authed(admin).PostAsync($"/api/admin/doctors/{doctor.DoctorId}/approve", null)).EnsureSuccessStatusCode();
        return doctor;
    }

    public static async Task<string> LoginAdminAsync(this MediSenseFactory factory)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { emailOrPhone = MediSenseFactory.AdminEmail, password = MediSenseFactory.AdminPassword });
        response.EnsureSuccessStatusCode();
        return (await response.ReadAs<AuthResponse>()).Token;
    }

    public static async Task LinkDoctorAsync(this MediSenseFactory factory, string patientToken, string doctorCode)
    {
        var response = await factory.Authed(patientToken).PostAsJsonAsync("/api/patient/link-doctor", new { doctorCode });
        response.EnsureSuccessStatusCode();
    }

    public static async Task<int> PatientIdAsync(this MediSenseFactory factory, string patientToken)
    {
        var profile = await factory.Authed(patientToken).GetAs<PatientProfileDto>("/api/patient/profile");
        return profile!.Id;
    }

    public static async Task<HttpResponseMessage> UploadScanAsync(this HttpClient client, byte[] bytes,
        string fileName = "skin.png", string contentType = "image/png")
    {
        using var form = new MultipartFormDataContent
        {
            { ImageContent(bytes, contentType), "Image", fileName },
        };
        return await client.PostAsync("/api/skin/scans", form);
    }

    public static async Task<HttpResponseMessage> SendVoiceAsync(this HttpClient client, int sessionId)
    {
        using var form = new MultipartFormDataContent
        {
            { ImageContent(new byte[] { 1, 2, 3, 4 }, "audio/webm"), "Audio", "voice.webm" },
        };
        return await client.PostAsync($"/api/assistant/sessions/{sessionId}/voice", form);
    }

    public static ByteArrayContent ImageContent(byte[] bytes, string contentType)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return content;
    }

    private static async Task<string> VerifyAsync(MediSenseFactory factory, HttpClient client, string email)
    {
        var code = factory.Emails.LatestCodeFor(email);
        var response = await client.PostAsJsonAsync("/api/auth/verify-otp", new { email, code });
        response.EnsureSuccessStatusCode();
        return (await response.ReadAs<AuthResponse>()).Token;
    }
}
