using System.Net;
using System.Net.Http.Json;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Tests;

public class AuthTests : IClassFixture<MediSenseFactory>
{
    private readonly MediSenseFactory _factory;

    public AuthTests(MediSenseFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Register_verify_login_and_me_works_end_to_end()
    {
        var email = Api.UniqueEmail("flow");
        var phone = Api.UniquePhone();
        await _factory.RegisterPatientAsync(email, "Flow Patient", phone);

        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { emailOrPhone = email, password = Api.PatientPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var auth = await login.ReadAs<AuthResponse>();
        Assert.Equal(UserRole.Patient, auth.User.Role);
        Assert.Equal(phone, auth.User.Phone);
        Assert.True(auth.ExpiresAt > DateTime.UtcNow.AddDays(6));

        var me = await _factory.Authed(auth.Token).GetAs<MeResponse>("/api/auth/me");
        Assert.Equal(email, me!.Email);
        Assert.True(me.EmailConfirmed);

        var profile = await _factory.Authed(auth.Token).GetAs<PatientProfileDto>("/api/patient/profile");
        Assert.Equal("O+", profile!.BloodType);
        Assert.Equal(new[] { "ضغط" }, profile.ChronicConditions);
    }

    [Theory]
    [InlineData("{0}")]           // 01012345678
    [InlineData("+2{0}")]         // +201012345678
    [InlineData("00 2{0}")]       // 00 201012345678
    public async Task Login_works_with_the_phone_number_in_any_common_format(string format)
    {
        var phone = Api.UniquePhone();
        await _factory.RegisterPatientAsync(Api.UniqueEmail("phone"), phone: phone);

        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { emailOrPhone = string.Format(format, phone), password = Api.PatientPassword });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Login_before_confirming_email_is_forbidden()
    {
        var email = Api.UniqueEmail("unconfirmed");
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register/patient", Api.PatientBody(email, Api.UniquePhone()));

        var login = await client.PostAsJsonAsync("/api/auth/login", new { emailOrPhone = email, password = Api.PatientPassword });

        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_returns_401()
    {
        var email = Api.UniqueEmail("wrongpass");
        await _factory.RegisterPatientAsync(email);

        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { emailOrPhone = email, password = "not-the-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Registration_needs_terms_and_an_egyptian_phone_number()
    {
        var client = _factory.CreateClient();
        var noTerms = new { fullName = "X", email = Api.UniqueEmail("terms"), phone = Api.UniquePhone(), password = Api.PatientPassword, acceptTerms = false };
        var badPhone = new { fullName = "X", email = Api.UniqueEmail("badphone"), phone = "12345", password = Api.PatientPassword, acceptTerms = true };

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register/patient", noTerms)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register/patient", badPhone)).StatusCode);
    }

    [Fact]
    public async Task Same_phone_or_email_twice_returns_409()
    {
        var email = Api.UniqueEmail("dup");
        var phone = Api.UniquePhone();
        await _factory.RegisterPatientAsync(email, phone: phone);
        var client = _factory.CreateClient();

        var sameEmail = await client.PostAsJsonAsync("/api/auth/register/patient", Api.PatientBody(email, Api.UniquePhone()));
        var samePhone = await client.PostAsJsonAsync("/api/auth/register/patient", Api.PatientBody(Api.UniqueEmail("dup2"), phone));

        Assert.Equal(HttpStatusCode.Conflict, sameEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, samePhone.StatusCode);
    }

    [Fact]
    public async Task Otp_locks_after_five_wrong_attempts_even_for_the_right_code()
    {
        var email = Api.UniqueEmail("otp");
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register/patient", Api.PatientBody(email, Api.UniquePhone()));
        var rightCode = _factory.Emails.LatestCodeFor(email);
        var wrongCode = rightCode == "000000" ? "111111" : "000000";

        HttpResponseMessage last = null!;
        for (var i = 0; i < 5; i++)
        {
            last = await client.PostAsJsonAsync("/api/auth/verify-otp", new { email, code = wrongCode });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        var withRightCode = await client.PostAsJsonAsync("/api/auth/verify-otp", new { email, code = rightCode });
        Assert.Equal(HttpStatusCode.TooManyRequests, withRightCode.StatusCode);
    }

    [Fact]
    public async Task Forgot_password_sends_a_code_and_reset_changes_the_password()
    {
        var email = Api.UniqueEmail("forgot");
        var phone = Api.UniquePhone();
        await _factory.RegisterPatientAsync(email, phone: phone);
        var client = _factory.CreateClient();

        var forgot = await client.PostAsJsonAsync("/api/auth/forgot-password", new { emailOrPhone = phone });
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        var code = _factory.Emails.LatestPasswordResetCodeFor(email);

        var reset = await client.PostAsJsonAsync("/api/auth/reset-password",
            new { emailOrPhone = phone, code, newPassword = "Brand-New-Pass-9" });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        var oldLogin = await client.PostAsJsonAsync("/api/auth/login", new { emailOrPhone = email, password = Api.PatientPassword });
        var newLogin = await client.PostAsJsonAsync("/api/auth/login", new { emailOrPhone = email, password = "Brand-New-Pass-9" });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);

        // الكود بيتستخدم مرة واحدة بس
        var again = await client.PostAsJsonAsync("/api/auth/reset-password", new { emailOrPhone = phone, code, newPassword = "Another-Pass-9" });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task Forgot_password_for_an_unknown_account_gives_the_same_answer()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/forgot-password", new { emailOrPhone = "nobody@test.local" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Password_and_otp_are_stored_hashed_not_as_plain_text()
    {
        var email = Api.UniqueEmail("hashed");
        await _factory.CreateClient().PostAsJsonAsync("/api/auth/register/patient", Api.PatientBody(email, Api.UniquePhone()));
        var code = _factory.Emails.LatestCodeFor(email);

        using var db = _factory.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Email == email);
        var otp = await db.EmailOtps.SingleAsync(o => o.Email == email);

        Assert.DoesNotContain(Api.PatientPassword, user.PasswordHash);
        Assert.DoesNotContain(code, otp.CodeHash);
        Assert.NotNull(user.AcceptedTermsAt);
    }

    [Fact]
    public async Task Protected_endpoint_without_token_returns_401()
    {
        var response = await _factory.CreateClient().GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
