using MediSenseAPIa.Data;
using MediSenseAPIa.Options;
using MediSenseAPIa.Services;
using MediSenseAPIa.Services.Ai;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MediSenseAPIa.Tests.Infrastructure;

// بيشغّل الـ API كامل جوه الاختبار، على داتابيز SQLite مؤقتة،
// وخدمة AI وهمية بنتحكم في ردودها، وإيميل بيتمسك بدل ما يتبعت
public class MediSenseFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@test.local";
    public const string AdminPassword = "Admin-Test-Password-1";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "medisense-tests", Guid.NewGuid().ToString("N"));

    public TestAiService Ai { get; } = new();
    public TestEmailSender Emails { get; } = new();
    public string UploadsPath => Path.Combine(_root, "uploads");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_root);

        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", "test-signing-key-that-is-long-enough-for-hs256-0123456789");
        builder.UseSetting("Admin:Email", AdminEmail);
        builder.UseSetting("Admin:Password", AdminPassword);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options.UseSqlite($"Data Source={Path.Combine(_root, "test.db")}"));

            services.Configure<StorageOptions>(options => options.RootPath = UploadsPath);

            services.RemoveAll<IAiService>();
            services.AddSingleton<IAiService>(Ai);

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);
        });
    }

    public AppDbContext CreateDbContext()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
        {
            return;
        }

        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
