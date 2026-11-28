using MediSenseAPIa.Models;
using MediSenseAPIa.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MediSenseAPIa.Data
{
    public static class DbSeeder
    {
        // مفيش تسجيل للأدمن من التطبيق. أول أدمن بيتعمل من الإعدادات (Admin:Email و Admin:Password)
        public static async Task SeedAdminAsync(IServiceProvider services)
        {
            var options = services.GetRequiredService<IOptions<AdminSeedOptions>>().Value;
            if (string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password))
            {
                return;
            }

            var db = services.GetRequiredService<AppDbContext>();
            var email = options.Email.Trim().ToLowerInvariant();
            if (await db.Users.AnyAsync(u => u.Email == email))
            {
                return;
            }

            var admin = new User
            {
                FullName = options.FullName,
                Email = email,
                Role = UserRole.Admin,
                EmailConfirmed = true,
            };
            admin.PasswordHash = services.GetRequiredService<IPasswordHasher<User>>().HashPassword(admin, options.Password);

            db.Users.Add(admin);
            await db.SaveChangesAsync();
        }
    }
}
