using System.Net;
using System.Net.Http.Json;
using MediSenseAPIa.Tests.Infrastructure;

namespace MediSenseAPIa.Tests;

public class AuthorizationTests : IClassFixture<MediSenseFactory>
{
    private readonly MediSenseFactory _factory;

    public AuthorizationTests(MediSenseFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/api/admin/dashboard")]
    [InlineData("/api/admin/stats")]
    [InlineData("/api/admin/doctors")]
    public async Task Patient_cannot_open_admin_endpoints(string url)
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));

        var response = await _factory.Authed(patient).GetAsync(url);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Patient_cannot_open_doctor_endpoints()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));

        var response = await _factory.Authed(patient).GetAsync("/api/doctor/patients");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // الـ policy بتشيك من الداتابيز: نفس الـ token بيشتغل أول ما الأدمن يوافق، من غير دخول تاني
    [Fact]
    public async Task Pending_doctor_sees_me_but_not_dashboard_until_admin_approves_with_the_same_token()
    {
        var doctor = await _factory.RegisterDoctorAsync(Api.UniqueEmail("doctor"));
        var client = _factory.Authed(doctor.Token);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/doctor/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/doctor/dashboard")).StatusCode);

        var admin = await _factory.LoginAdminAsync();
        (await _factory.Authed(admin).PostAsync($"/api/admin/doctors/{doctor.DoctorId}/approve", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/doctor/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Rejecting_a_doctor_blocks_them_immediately_with_the_same_token()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var client = _factory.Authed(doctor.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/doctor/dashboard")).StatusCode);

        var admin = await _factory.LoginAdminAsync();
        (await _factory.Authed(admin).PostAsJsonAsync($"/api/admin/doctors/{doctor.DoctorId}/reject", new { reason = "Test" }))
            .EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/doctor/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Doctor_cannot_see_a_patient_who_is_not_theirs()
    {
        var doctorA = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor-a"));
        var doctorB = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor-b"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctorA.Code);
        var profile = await _factory.Authed(patient).GetAs<MediSenseAPIa.Dtos.PatientProfileDto>("/api/patient/profile");

        var asOwnDoctor = await _factory.Authed(doctorA.Token).GetAsync($"/api/doctor/patients/{profile!.Id}");
        var asOtherDoctor = await _factory.Authed(doctorB.Token).GetAsync($"/api/doctor/patients/{profile.Id}");

        Assert.Equal(HttpStatusCode.OK, asOwnDoctor.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asOtherDoctor.StatusCode);
    }

    [Fact]
    public async Task Patient_cannot_link_to_a_doctor_who_is_not_approved()
    {
        var pendingDoctor = await _factory.RegisterDoctorAsync(Api.UniqueEmail("pending"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));

        var response = await _factory.Authed(patient).PostAsJsonAsync("/api/patient/link-doctor", new { doctorCode = pendingDoctor.Code });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
