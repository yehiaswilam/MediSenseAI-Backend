using System.Net;
using System.Text;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Infrastructure;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using MediSenseAPIa.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace MediSenseAPIa.Tests;

public class SkinScanTests : IClassFixture<MediSenseFactory>
{
    private readonly MediSenseFactory _factory;

    public SkinScanTests(MediSenseFactory factory)
    {
        _factory = factory;
        _factory.Ai.IsDown = false;
    }

    // رحلة الفحص: الصورة تتحفظ ← تتبعت للـ AI ← النتيجة تتحفظ ← الدكتور يتنبّه لو الخطورة عالية
    [Fact]
    public async Task High_risk_scan_is_saved_and_the_doctor_is_notified()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        _factory.Ai.NextSkinRisk = RiskLevel.High;

        var response = await _factory.Authed(patient).UploadScanAsync(Api.TinyPng);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var scan = await response.ReadAs<SkinScanDto>();
        Assert.Equal(RiskLevel.High, scan.RiskLevel);
        Assert.Equal("Eczema", scan.ConditionName);
        Assert.NotNull(scan.AiResponse);

        var notifications = await _factory.Authed(doctor.Token).GetAs<NotificationListDto>("/api/notifications");
        Assert.Contains(notifications!.Items, n => n.Type == NotificationTypes.HighRiskSkinScan && n.RelatedId == scan.Id);
    }

    [Fact]
    public async Task Low_risk_scan_does_not_notify_the_doctor()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        _factory.Ai.NextSkinRisk = RiskLevel.Low;

        (await _factory.Authed(patient).UploadScanAsync(Api.TinyPng)).EnsureSuccessStatusCode();

        var notifications = await _factory.Authed(doctor.Token).GetAs<NotificationListDto>("/api/notifications");
        Assert.DoesNotContain(notifications!.Items, n => n.Type == NotificationTypes.HighRiskSkinScan);
    }

    [Fact]
    public async Task A_text_file_renamed_to_png_is_rejected()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));

        var response = await _factory.Authed(patient).UploadScanAsync(Encoding.UTF8.GetBytes("this is not an image"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_image_over_10_mb_is_rejected()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        var tooBig = new byte[UploadRules.MaxFileBytes + 1];
        Api.TinyPng.CopyTo(tooBig, 0);

        var response = await _factory.Authed(patient).UploadScanAsync(tooBig);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task When_the_ai_service_is_down_returns_503_and_saves_nothing()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        var client = _factory.Authed(patient);
        var skinFolder = Path.Combine(_factory.UploadsPath, "skin");
        var filesBefore = Directory.Exists(skinFolder) ? Directory.GetFiles(skinFolder).Length : 0;
        _factory.Ai.IsDown = true;

        try
        {
            var response = await client.UploadScanAsync(Api.TinyPng);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var problem = await response.ReadAs<ProblemDetails>();
            Assert.Equal(AiUnavailableExceptionHandler.Message, problem.Detail);
        }
        finally
        {
            _factory.Ai.IsDown = false;
        }

        var scans = await client.GetAs<List<SkinScanDto>>("/api/skin/scans");
        Assert.Empty(scans!);
        var filesAfter = Directory.Exists(skinFolder) ? Directory.GetFiles(skinFolder).Length : 0;
        Assert.Equal(filesBefore, filesAfter);

        // باقي التطبيق شغّال عادي
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/patient/profile")).StatusCode);
    }

    [Fact]
    public async Task Scan_image_is_only_visible_to_its_owner_and_their_doctor()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var otherDoctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("other-doctor"));
        var owner = await _factory.RegisterPatientAsync(Api.UniqueEmail("owner"));
        var otherPatient = await _factory.RegisterPatientAsync(Api.UniqueEmail("other"));
        await _factory.LinkDoctorAsync(owner, doctor.Code);
        var scan = await (await _factory.Authed(owner).UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();

        var asOwner = await _factory.Authed(owner).GetAsync(scan.ImageUrl);
        var asDoctor = await _factory.Authed(doctor.Token).GetAsync(scan.ImageUrl);
        var asOtherPatient = await _factory.Authed(otherPatient).GetAsync(scan.ImageUrl);
        var asOtherDoctor = await _factory.Authed(otherDoctor.Token).GetAsync(scan.ImageUrl);
        var anonymous = await _factory.CreateClient().GetAsync(scan.ImageUrl);

        Assert.Equal(HttpStatusCode.OK, asOwner.StatusCode);
        Assert.Equal("image/png", asOwner.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Api.TinyPng, await asOwner.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.OK, asDoctor.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asOtherPatient.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asOtherDoctor.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Patient_only_sees_their_own_scans()
    {
        var first = await _factory.RegisterPatientAsync(Api.UniqueEmail("first"));
        var second = await _factory.RegisterPatientAsync(Api.UniqueEmail("second"));
        var scan = await (await _factory.Authed(first).UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();

        var secondList = await _factory.Authed(second).GetAs<List<SkinScanDto>>("/api/skin/scans");
        var secondGet = await _factory.Authed(second).GetAsync($"/api/skin/scans/{scan.Id}");

        Assert.Empty(secondList!);
        Assert.Equal(HttpStatusCode.NotFound, secondGet.StatusCode);
    }
}
