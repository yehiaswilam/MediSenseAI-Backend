using System.Reflection;
using Microsoft.Extensions.Configuration.UserSecrets;

namespace MediSenseAPIa.Infrastructure
{
    // لو الإعدادات ناقصة وقت التشغيل: بيوصف الـ API شايف إيه بالظبط،
    // عشان نعرف السبب من رسالة الخطأ على طول
    public static class StartupDiagnostics
    {
        public static string Describe(WebApplicationBuilder builder)
        {
            var secretsId = typeof(Program).Assembly.GetCustomAttribute<UserSecretsIdAttribute>()?.UserSecretsId;
            var secretsPath = secretsId == null ? "(no UserSecretsId in the build)" : PathHelper.GetSecretsPathFromSecretsId(secretsId);
            var sources = ((IConfigurationRoot)builder.Configuration).Providers.Select(p => p.ToString());

            return $"Environment: '{builder.Environment.EnvironmentName}'. " +
                   $"Content root: '{builder.Environment.ContentRootPath}'. " +
                   $"User-secrets file: '{secretsPath}' (exists: {File.Exists(secretsPath)}). " +
                   $"Config sources: {string.Join(" | ", sources)}.";
        }
    }
}
