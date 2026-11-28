using System.Text;
using System.Text.Json.Serialization;
using MediSenseAPIa.Authorization;
using MediSenseAPIa.Data;
using MediSenseAPIa.Infrastructure;
using MediSenseAPIa.Models;
using MediSenseAPIa.Options;
using MediSenseAPIa.Services;
using MediSenseAPIa.Services.Ai;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---------- الإعدادات (من appsettings.json + user-secrets + متغيرات البيئة) ----------
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection("Ai"));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.Configure<AdminSeedOptions>(builder.Configuration.GetSection("Admin"));

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
var usingTemporaryJwtKey = false;
if (Encoding.UTF8.GetByteCount(jwt.Key) < 32 && builder.Environment.IsDevelopment())
{
    // على جهاز التطوير بس: لو المفتاح مش متحط في user-secrets، بنعمل مفتاح عشوائي للتشغيلة دي
    // عشان الـ API يشتغل. الـ tokens بتبطل بعد ما تقفله، فالأحسن تحط المفتاح في user-secrets
    jwt.Key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    builder.Services.PostConfigure<JwtOptions>(options => options.Key = jwt.Key);
    usingTemporaryJwtKey = true;
}
else if (Encoding.UTF8.GetByteCount(jwt.Key) < 32)
{
    // على السيرفر: من غير مفتاح الـ API مبيشتغلش خالص
    throw new InvalidOperationException(
        $"Jwt:Key is missing or shorter than 32 characters. {StartupDiagnostics.Describe(builder)} " +
        "On your machine, run it in Development (the http or https profile in Visual Studio), where the key comes from user-secrets " +
        "(set it with: dotnet user-secrets set \"Jwt:Key\" \"<a long random secret>\"). On the server, set the Jwt__Key environment variable.");
}

// ---------- الداتابيز (SQL Server) ----------
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        // 140 = SQL Server 2017، فالـ SQL اللي EF بيكتبه يشتغل على 2017 وأي نسخة أحدث
        sql => sql.UseCompatibilityLevel(140)));

// ---------- الدخول (JWT) والصلاحيات (Roles + ApprovedDoctor) ----------
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // بنسيب أسماء الـ claims زي ما هي (sub, role) من غير ما ASP.NET يغيّرها
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            NameClaimType = AppClaims.Name,
            RoleClaimType = AppClaims.Role,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Policies.ApprovedDoctor, policy => policy
        .RequireRole(nameof(UserRole.Doctor))
        .AddRequirements(new ApprovedDoctorRequirement()));
});
builder.Services.AddScoped<IAuthorizationHandler, ApprovedDoctorHandler>();

// ---------- الخدمات ----------
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<IPasswordHasher<EmailOtp>, PasswordHasher<EmailOtp>>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<OtpService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddSingleton<FileStorage>();

// الإيميل: SMTP لو متظبط، وإلا بيتكتب في الـ console (للتطوير)
if (string.IsNullOrWhiteSpace(builder.Configuration["Smtp:Host"]))
{
    builder.Services.AddSingleton<IEmailSender, ConsoleEmailSender>();
}
else
{
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
}

// خدمة الـ AI: الوهمية لحد ما خدمة Python تجهز، أو الحقيقية بـ HttpClient
var ai = builder.Configuration.GetSection("Ai").Get<AiOptions>() ?? new AiOptions();
if (ai.UseFake)
{
    builder.Services.AddSingleton<IAiService, FakeAiService>();
}
else
{
    builder.Services.AddHttpClient<IAiService, HttpAiService>(client =>
    {
        client.BaseAddress = new Uri(ai.BaseUrl.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(ai.TimeoutSeconds);
    });
}

// لو خدمة الـ AI واقعة: 503 برسالة واضحة بدل ما الـ API يقع
builder.Services.AddExceptionHandler<AiUnavailableExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // الـ enums بتطلع في الـ JSON كنص ("High") مش رقم
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// توثيق الـ API (OpenAPI) اللي Scalar بيعرضه، ومعاه زرار تحط فيه الـ token
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, cancellationToken) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "حط الـ token اللي رجع من login أو verify-otp",
        };
        document.Security ??= new List<OpenApiSecurityRequirement>();
        document.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>(),
        });
        return Task.CompletedTask;
    });
});

var app = builder.Build();

if (usingTemporaryJwtKey)
{
    app.Logger.LogWarning(
        "Jwt:Key was not found in user-secrets, so a temporary key is used for this run. Tokens stop working when the app restarts. {Details}",
        StartupDiagnostics.Describe(builder));
}

if (app.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(app.Configuration["Admin:Password"]))
{
    app.Logger.LogWarning("Admin:Email / Admin:Password are not in user-secrets, so no admin account is created on this run.");
}

// ---------- تجهيز الداتابيز ----------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (app.Environment.IsEnvironment("Testing"))
    {
        // الاختبارات بتشتغل على داتابيز مؤقتة بتتعمل من الـ model على طول
        db.Database.EnsureCreated();
    }
    else if (app.Environment.IsDevelopment())
    {
        // على جهازك: أي migration جديدة بتتطبّق لوحدها
        db.Database.Migrate();
    }

    await DbSeeder.SeedAdminAsync(scope.ServiceProvider);
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.AddPreferredSecuritySchemes("Bearer"));
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
