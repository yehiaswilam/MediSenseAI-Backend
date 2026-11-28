using System.Net;
using System.Net.Http.Json;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using MediSenseAPIa.Tests.Infrastructure;

namespace MediSenseAPIa.Tests;

public class DoctorAndPatientTests : IClassFixture<MediSenseFactory>
{
    private readonly MediSenseFactory _factory;

    public DoctorAndPatientTests(MediSenseFactory factory)
    {
        _factory = factory;
        _factory.Ai.IsDown = false;
    }

    [Fact]
    public async Task Doctor_patient_list_is_sorted_by_highest_risk_in_the_last_7_days()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var quiet = await _factory.RegisterPatientAsync(Api.UniqueEmail("quiet"), "Quiet Patient");
        var low = await _factory.RegisterPatientAsync(Api.UniqueEmail("low"), "Low Patient");
        var emergency = await _factory.RegisterPatientAsync(Api.UniqueEmail("emergency"), "Emergency Patient");
        foreach (var patient in new[] { quiet, low, emergency })
        {
            await _factory.LinkDoctorAsync(patient, doctor.Code);
        }

        _factory.Ai.NextSkinRisk = RiskLevel.Low;
        (await _factory.Authed(low).UploadScanAsync(Api.TinyPng)).EnsureSuccessStatusCode();
        _factory.Ai.NextSkinRisk = RiskLevel.Emergency;
        (await _factory.Authed(emergency).UploadScanAsync(Api.TinyPng)).EnsureSuccessStatusCode();

        var list = (await _factory.Authed(doctor.Token).GetAs<List<DoctorPatientListItemDto>>("/api/doctor/patients"))!;

        Assert.Equal(new[] { "Emergency Patient", "Low Patient", "Quiet Patient" }, list.Select(p => p.FullName));
        Assert.Equal(RiskLevel.Emergency, list[0].HighestRiskLast7Days);
        Assert.Null(list[2].HighestRiskLast7Days);
    }

    [Fact]
    public async Task Doctor_review_is_saved_and_the_patient_is_notified()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        var scan = await (await _factory.Authed(patient).UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();

        var review = await _factory.Authed(doctor.Token).PostAsJsonAsync($"/api/doctor/skin-scans/{scan.Id}/review",
            new { decision = "Confirmed", notes = "Looks fine, follow up in a month." });

        Assert.Equal(HttpStatusCode.OK, review.StatusCode);
        var reviewed = await _factory.Authed(patient).GetAs<SkinScanDto>($"/api/skin/scans/{scan.Id}");
        Assert.Equal("Looks fine, follow up in a month.", reviewed!.DoctorNotes);
        Assert.Equal(ReviewDecision.Confirmed, reviewed.ReviewDecision);
        var notifications = await _factory.Authed(patient).GetAs<NotificationListDto>("/api/notifications");
        Assert.Contains(notifications!.Items, n => n.Type == NotificationTypes.SkinScanReviewed);
    }

    [Fact]
    public async Task Doctor_cannot_review_a_scan_of_someone_elses_patient()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var otherDoctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("other"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        var scan = await (await _factory.Authed(patient).UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();

        var review = await _factory.Authed(otherDoctor.Token).PostAsJsonAsync($"/api/doctor/skin-scans/{scan.Id}/review", new { decision = "Confirmed" });

        Assert.Equal(HttpStatusCode.NotFound, review.StatusCode);
    }

    // المريض مربوط بدكتور واحد بس
    [Fact]
    public async Task Patient_must_unlink_before_linking_another_doctor()
    {
        var first = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("first"));
        var second = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("second"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        var client = _factory.Authed(patient);
        await _factory.LinkDoctorAsync(patient, first.Code);

        var whileLinked = await client.PostAsJsonAsync("/api/patient/link-doctor", new { doctorCode = second.Code });
        Assert.Equal(HttpStatusCode.Conflict, whileLinked.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/patient/link-doctor")).StatusCode);
        var afterUnlink = await client.PostAsJsonAsync("/api/patient/link-doctor", new { doctorCode = second.Code.ToLowerInvariant() });
        Assert.Equal(HttpStatusCode.OK, afterUnlink.StatusCode);

        var profile = await afterUnlink.ReadAs<PatientProfileDto>();
        Assert.Equal(second.DoctorId, profile.Doctor!.Id);
        Assert.NotNull(profile.LinkedAt);
    }

    [Fact]
    public async Task Patient_can_update_their_profile()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));

        var newPhone = Api.UniquePhone();

        var response = await _factory.Authed(patient).PutAsJsonAsync("/api/patient/profile",
            new { fullName = "New Name", phone = newPhone, dateOfBirth = "1985-02-03", gender = "Female", bloodType = "AB-",
                  chronicConditions = new[] { "سكر", " سكر ", "ربو", "" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.ReadAs<PatientProfileDto>();
        Assert.Equal("New Name", profile.FullName);
        Assert.Equal(newPhone, profile.Phone);
        Assert.Equal("AB-", profile.BloodType);
        Assert.Equal(new DateOnly(1985, 2, 3), profile.DateOfBirth);
        Assert.Equal(new[] { "سكر", "ربو" }, profile.ChronicConditions);
    }

    [Fact]
    public async Task Vital_readings_are_assessed_and_high_risk_notifies_the_doctor()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        _factory.Ai.NextVitalsRisk = RiskLevel.High;

        var response = await _factory.Authed(patient).PostAsJsonAsync("/api/vitals",
            new { heartRate = 135, systolicPressure = 150, diastolicPressure = 95 });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var reading = await response.ReadAs<VitalReadingDto>();
        Assert.Equal(RiskLevel.High, reading.RiskLevel);
        Assert.Equal("test assessment", reading.Assessment);

        var mine = await _factory.Authed(patient).GetAs<List<VitalReadingDto>>("/api/vitals");
        Assert.Single(mine!);
        var notifications = await _factory.Authed(doctor.Token).GetAs<NotificationListDto>("/api/notifications");
        Assert.Contains(notifications!.Items, n => n.Type == NotificationTypes.HighRiskVitals);
    }

    [Fact]
    public async Task Doctor_patient_detail_has_daily_vital_averages()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        _factory.Ai.NextVitalsRisk = RiskLevel.Low;
        var client = _factory.Authed(patient);
        var today = DateTime.UtcNow.Date.AddHours(1);
        await client.PostAsJsonAsync("/api/vitals", new { heartRate = 70, recordedAt = today.AddDays(-1) });
        await client.PostAsJsonAsync("/api/vitals", new { heartRate = 80, recordedAt = today });
        await client.PostAsJsonAsync("/api/vitals", new { heartRate = 90, recordedAt = today.AddMinutes(5) });
        var profile = await client.GetAs<PatientProfileDto>("/api/patient/profile");

        var detail = await _factory.Authed(doctor.Token).GetAs<DoctorPatientDetailDto>($"/api/doctor/patients/{profile!.Id}");

        Assert.Equal(2, detail!.VitalsDailyAverages.Count);
        Assert.Equal(70, detail.VitalsDailyAverages[0].HeartRate);
        Assert.Equal(85, detail.VitalsDailyAverages[1].HeartRate);
        Assert.Equal(2, detail.VitalsDailyAverages[1].ReadingsCount);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"heartRate\": 700}")]
    public async Task Empty_or_impossible_vital_readings_are_rejected(string json)
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));

        var response = await _factory.Authed(patient).PostAsync("/api/vitals",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Notifications_can_be_marked_read()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        var client = _factory.Authed(doctor.Token);

        var before = await client.GetAs<NotificationListDto>("/api/notifications");
        Assert.True(before!.UnreadCount >= 2); // تمت الموافقة + مريض جديد

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/notifications/{before.Items[0].Id}/read", null)).StatusCode);
        var readAll = await (await client.PostAsync("/api/notifications/read-all", null)).ReadAs<UpdatedCountResponse>();
        Assert.Equal(before.UnreadCount - 1, readAll.Updated);

        var after = await client.GetAs<NotificationListDto>("/api/notifications");
        Assert.Equal(0, after!.UnreadCount);
    }
}
