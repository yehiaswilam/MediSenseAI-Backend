using System.Net;
using System.Net.Http.Json;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using MediSenseAPIa.Tests.Infrastructure;

namespace MediSenseAPIa.Tests;

public class AssistantAndAdminTests : IClassFixture<MediSenseFactory>
{
    private readonly MediSenseFactory _factory;

    public AssistantAndAdminTests(MediSenseFactory factory)
    {
        _factory = factory;
        _factory.Ai.IsDown = false;
    }

    [Fact]
    public async Task Assistant_session_asks_questions_then_ends_with_a_report()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        var client = _factory.Authed(patient);
        var session = await (await client.PostAsync("/api/assistant/sessions", null)).ReadAs<AssistantSessionDto>();

        AssistantTurnDto turn = null!;
        foreach (var text in new[] { "عندي صداع", "من يومين", "بالليل أكتر", "لا مش باخد أدوية" })
        {
            var response = await client.PostAsJsonAsync($"/api/assistant/sessions/{session.Id}/messages", new { text });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            turn = await response.ReadAs<AssistantTurnDto>();
        }

        Assert.Equal(SessionStatus.Completed, turn.SessionStatus);
        Assert.NotNull(turn.Report);

        var full = await client.GetAs<AssistantSessionDto>($"/api/assistant/sessions/{session.Id}");
        Assert.Equal(8, full!.Messages.Count);
        Assert.Equal(MessageSender.Patient, full.Messages[0].Sender);
        Assert.Equal(MessageSender.Assistant, full.Messages[1].Sender);

        var afterEnd = await client.PostAsJsonAsync($"/api/assistant/sessions/{session.Id}/messages", new { text = "تاني" });
        Assert.Equal(HttpStatusCode.Conflict, afterEnd.StatusCode);
    }

    [Fact]
    public async Task Emergency_symptoms_end_the_session_and_notify_the_doctor()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        var client = _factory.Authed(patient);
        var session = await (await client.PostAsync("/api/assistant/sessions", null)).ReadAs<AssistantSessionDto>();

        var turn = await (await client.PostAsJsonAsync($"/api/assistant/sessions/{session.Id}/messages",
            new { text = "عندي ألم في الصدر جامد" })).ReadAs<AssistantTurnDto>();

        Assert.Equal(SessionStatus.Completed, turn.SessionStatus);
        Assert.Equal(RiskLevel.Emergency, turn.RiskLevel);
        var notifications = await _factory.Authed(doctor.Token).GetAs<NotificationListDto>("/api/notifications");
        Assert.Contains(notifications!.Items, n => n.Type == NotificationTypes.HighRiskAssistantSession && n.RelatedId == session.Id);

        // الدكتور يقدر يفتح الجلسة ويراجعها
        var asDoctor = await _factory.Authed(doctor.Token).GetAs<AssistantSessionDto>($"/api/doctor/assistant-sessions/{session.Id}");
        Assert.NotNull(asDoctor!.Report);
        var review = await _factory.Authed(doctor.Token).PostAsJsonAsync($"/api/doctor/assistant-sessions/{session.Id}/review",
            new { decision = "Confirmed", notes = "Called the patient." });
        Assert.Equal(HttpStatusCode.OK, review.StatusCode);
    }

    // شاشة "احكي أعراضك": تسجيلة واحدة ← النص والأعراض والخطورة والنصيحة على طول
    [Fact]
    public async Task One_voice_recording_gives_the_full_result_right_away()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        var client = _factory.Authed(patient);
        var session = await (await client.PostAsync("/api/assistant/sessions", null)).ReadAs<AssistantSessionDto>();

        var response = await client.SendVoiceAsync(session.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var turn = await response.ReadAs<AssistantTurnDto>();
        Assert.True(turn.PatientMessage.HasAudio);
        Assert.Contains("صداع", turn.PatientMessage.Content);
        Assert.Equal(SessionStatus.Completed, turn.SessionStatus);
        Assert.Contains("صداع", turn.Symptoms);
        Assert.Contains("سخونية", turn.Symptoms);
        Assert.Equal(RiskLevel.Medium, turn.RiskLevel);
        Assert.False(string.IsNullOrWhiteSpace(turn.Advice));

        var list = await client.GetAs<List<AssistantSessionSummaryDto>>("/api/assistant/sessions");
        Assert.Contains("صداع", list!.Single(s => s.Id == session.Id).Symptoms);
    }

    [Fact]
    public async Task Patient_cannot_use_another_patients_session()
    {
        var owner = await _factory.RegisterPatientAsync(Api.UniqueEmail("owner"));
        var other = await _factory.RegisterPatientAsync(Api.UniqueEmail("other"));
        var session = await (await _factory.Authed(owner).PostAsync("/api/assistant/sessions", null)).ReadAs<AssistantSessionDto>();

        var response = await _factory.Authed(other).PostAsJsonAsync($"/api/assistant/sessions/{session.Id}/messages", new { text = "hi" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Admin_sees_pending_doctors_their_license_and_the_dashboards()
    {
        var doctor = await _factory.RegisterDoctorAsync(Api.UniqueEmail("pending"));
        var admin = _factory.Authed(await _factory.LoginAdminAsync());

        var pending = await admin.GetAs<List<AdminDoctorDto>>("/api/admin/doctors?status=Pending");
        var entry = Assert.Single(pending!, d => d.Id == doctor.DoctorId);
        Assert.StartsWith("MS-", entry.Code);

        var license = await admin.GetAsync(entry.LicenseImageUrl);
        Assert.Equal(HttpStatusCode.OK, license.StatusCode);
        Assert.Equal(Api.TinyPng, await license.Content.ReadAsByteArrayAsync());

        var dashboard = await admin.GetAs<AdminDashboardDto>("/api/admin/dashboard");
        Assert.True(dashboard!.PendingDoctors >= 1);

        var stats = await admin.GetAs<AdminStatsDto>("/api/admin/stats?days=7");
        Assert.Equal(7, stats!.Daily.Count);
        Assert.True(stats.Daily[^1].NewDoctors >= 1);
        Assert.Equal(4, stats.SkinScanRiskDistribution.Count);

        var notifications = await admin.GetAs<NotificationListDto>("/api/notifications");
        Assert.Contains(notifications!.Items, n => n.Type == NotificationTypes.DoctorPendingApproval && n.RelatedId == doctor.DoctorId);
    }

    [Fact]
    public async Task Doctor_dashboard_counts_pending_reviews_and_high_risk_patients()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        _factory.Ai.NextSkinRisk = RiskLevel.High;
        (await _factory.Authed(patient).UploadScanAsync(Api.TinyPng)).EnsureSuccessStatusCode();

        var dashboard = await _factory.Authed(doctor.Token).GetAs<DoctorDashboardDto>("/api/doctor/dashboard");

        Assert.Equal(1, dashboard!.TotalPatients);
        Assert.Equal(1, dashboard.HighRiskPatientsLast7Days);
        Assert.Equal(1, dashboard.PendingSkinScanReviews);
        Assert.Equal(1, dashboard.RiskBreakdownLast7Days[RiskLevel.High]);
        Assert.Equal(7, dashboard.ActivityLast7Days.Count);
        Assert.Equal(1, dashboard.ActivityLast7Days[^1].Count);
    }
}
