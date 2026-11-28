using System.Net;
using System.Net.Http.Json;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using MediSenseAPIa.Tests.Infrastructure;

namespace MediSenseAPIa.Tests;

// الحاجات اللي اتضافت عشان تطابق تصميم الـ UI/UX
public class DesignFeatureTests : IClassFixture<MediSenseFactory>
{
    private readonly MediSenseFactory _factory;

    public DesignFeatureTests(MediSenseFactory factory)
    {
        _factory = factory;
        _factory.Ai.IsDown = false;
        _factory.Ai.NextSkinRisk = RiskLevel.Low;
        _factory.Ai.NextVitalsRisk = RiskLevel.Low;
        _factory.Ai.NextTrendAlert = null;
    }

    private async Task<(string Patient, (string Token, int DoctorId, string Code) Doctor, int PatientId)> LinkedPairAsync()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));
        await _factory.LinkDoctorAsync(patient, doctor.Code);
        return (patient, doctor, await _factory.PatientIdAsync(patient));
    }

    // صفحة 7: الحالات المحتملة بنسبها والاسم بالعربي والتوصية
    [Fact]
    public async Task Skin_result_has_predictions_arabic_name_and_recommendation()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("patient"));

        var scan = await (await _factory.Authed(patient).UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();

        Assert.Equal("إكزيما", scan.ConditionNameAr);
        Assert.Equal("يُفضّل متابعة مع دكتور جلدية.", scan.Recommendation);
        Assert.Equal(3, scan.Predictions.Count);
        Assert.Equal(("Dermatitis", "التهاب جلد تلامسي", 0.15), (scan.Predictions[1].Label, scan.Predictions[1].LabelAr, scan.Predictions[1].Confidence));
    }

    // صفحة 7: زرار "ابعت النتيجة لدكتورك"
    [Fact]
    public async Task Send_scan_to_doctor_alerts_the_doctor_once()
    {
        var (patient, doctor, _) = await LinkedPairAsync();
        var client = _factory.Authed(patient);
        var scan = await (await client.UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();
        Assert.Null(scan.DoctorNotifiedAt);

        var first = await client.PostAsync($"/api/skin/scans/{scan.Id}/send-to-doctor", null);
        var second = await client.PostAsync($"/api/skin/scans/{scan.Id}/send-to-doctor", null);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.NotNull((await first.ReadAs<SkinScanDto>()).DoctorNotifiedAt);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var alerts = await _factory.Authed(doctor.Token).GetAs<List<DoctorAlertDto>>("/api/doctor/alerts");
        var shared = Assert.Single(alerts!, a => a.Type == NotificationTypes.SkinScanShared);
        Assert.Equal(scan.Id, shared.RelatedId);
        Assert.Equal("Test Patient", shared.PatientName);
    }

    [Fact]
    public async Task Send_to_doctor_without_a_linked_doctor_returns_409()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("alone"));
        var client = _factory.Authed(patient);
        var scan = await (await client.UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();

        var response = await client.PostAsync($"/api/skin/scans/{scan.Id}/send-to-doctor", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // صفحة 11: "نتايجي" فيها كل الأنواع، مع فلتر
    [Fact]
    public async Task Results_feed_mixes_skin_voice_and_vitals_with_a_filter()
    {
        var patient = await _factory.RegisterPatientAsync(Api.UniqueEmail("results"));
        var client = _factory.Authed(patient);
        (await client.UploadScanAsync(Api.TinyPng)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/vitals", new { systolicPressure = 128, diastolicPressure = 84 })).EnsureSuccessStatusCode();
        var session = await (await client.PostAsync("/api/assistant/sessions", null)).ReadAs<AssistantSessionDto>();
        (await client.SendVoiceAsync(session.Id)).EnsureSuccessStatusCode();

        var all = (await client.GetAs<List<PatientResultDto>>("/api/patient/results"))!;
        var onlyVitals = await client.GetAs<List<PatientResultDto>>("/api/patient/results?type=vitals");
        var wrongType = await client.GetAsync("/api/patient/results?type=xray");

        Assert.Equal(new[] { "skin", "vitals", "voice" }, all.Select(r => r.Type).OrderBy(t => t));
        Assert.Contains(all, r => r.Title == "فحص جلد · إكزيما 78%");
        Assert.Contains(all, r => r.Title == "الضغط 128/84");
        Assert.Contains(all, r => r.Type == "voice" && r.Title.Contains("صداع"));
        Assert.Single(onlyVitals!);
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
    }

    // صفحة 9 و 12: التنبيه المبكر بيوصل للدكتور وللمريض، وبيظهر في ملخص القياسات
    [Fact]
    public async Task Trend_alert_reaches_doctor_and_patient_and_shows_in_the_summary()
    {
        var (patient, doctor, _) = await LinkedPairAsync();
        var client = _factory.Authed(patient);
        (await client.PostAsJsonAsync("/api/vitals", new { heartRate = 88, temperature = 37.2 })).EnsureSuccessStatusCode();
        _factory.Ai.NextTrendAlert = "نسبة الأكسجين بتقل في آخر 6 قراءات";
        _factory.Ai.NextVitalsRisk = RiskLevel.Medium;

        var response = await client.PostAsJsonAsync("/api/vitals", new { oxygenSaturation = 92, note = "بعد مجهود" });

        var reading = await response.ReadAs<VitalReadingDto>();
        Assert.Equal("بعد مجهود", reading.Note);
        Assert.Equal("نسبة الأكسجين بتقل في آخر 6 قراءات", reading.TrendAlert);
        Assert.NotNull(reading.DoctorNotifiedAt);

        var doctorAlerts = await _factory.Authed(doctor.Token).GetAs<List<DoctorAlertDto>>("/api/doctor/alerts");
        Assert.Contains(doctorAlerts!, a => a.Type == NotificationTypes.VitalsTrendAlert && a.RelatedId == reading.Id);
        var patientNotes = await client.GetAs<NotificationListDto>("/api/notifications");
        Assert.Contains(patientNotes!.Items, n => n.Type == NotificationTypes.VitalsEarlyWarning && n.Message.Contains("اتبعت تنبيه لدكتورك"));

        var summary = await client.GetAs<VitalsSummaryDto>("/api/vitals/summary");
        Assert.Equal(92, summary!.OxygenSaturation!.Value);
        Assert.Equal(88, summary.HeartRate!.Value);
        Assert.Equal(37.2, summary.Temperature!.Value);
        Assert.Null(summary.BloodPressure);
        Assert.Equal("نسبة الأكسجين بتقل في آخر 6 قراءات", summary.TrendAlert);
        Assert.Equal(2, summary.Readings.Count);
    }

    // صفحة 14: "دوّر على الدكتور" قبل الربط
    [Fact]
    public async Task Patient_can_look_up_an_approved_doctor_by_code()
    {
        var doctor = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("doctor"));
        var pending = await _factory.RegisterDoctorAsync(Api.UniqueEmail("pending"));
        var patient = _factory.Authed(await _factory.RegisterPatientAsync(Api.UniqueEmail("patient")));

        var found = await patient.GetAsync($"/api/patient/doctors/{doctor.Code.ToLowerInvariant()}");
        var notApproved = await patient.GetAsync($"/api/patient/doctors/{pending.Code}");

        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        Assert.Equal("Dermatology", (await found.ReadAs<DoctorSummaryDto>()).Specialty);
        Assert.Equal(HttpStatusCode.NotFound, notApproved.StatusCode);
    }

    // صفحة 17: "تعديل التشخيص" لازم يكون معاه التشخيص، والتنبيه بتاع الفحص بيتقفل
    [Fact]
    public async Task Modified_review_needs_a_diagnosis_notifies_the_patient_and_closes_the_alert()
    {
        var (patient, doctor, _) = await LinkedPairAsync();
        _factory.Ai.NextSkinRisk = RiskLevel.High;
        var scan = await (await _factory.Authed(patient).UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();
        var doctorClient = _factory.Authed(doctor.Token);
        Assert.Contains(await doctorClient.GetAs<List<DoctorAlertDto>>("/api/doctor/alerts?status=critical") ?? [], a => a.RelatedId == scan.Id);

        var missing = await doctorClient.PostAsJsonAsync($"/api/doctor/skin-scans/{scan.Id}/review", new { decision = "Modified" });
        var modified = await doctorClient.PostAsJsonAsync($"/api/doctor/skin-scans/{scan.Id}/review",
            new { decision = "Modified", diagnosis = "Contact dermatitis" });

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, modified.StatusCode);
        var reviewed = await modified.ReadAs<SkinScanDto>();
        Assert.Equal(ReviewDecision.Modified, reviewed.ReviewDecision);
        Assert.Equal("Contact dermatitis", reviewed.DoctorDiagnosis);

        var patientNotes = await _factory.Authed(patient).GetAs<NotificationListDto>("/api/notifications");
        Assert.Contains(patientNotes!.Items, n => n.Type == NotificationTypes.SkinScanReviewed && n.Message.Contains("Contact dermatitis"));
        var open = await doctorClient.GetAs<List<DoctorAlertDto>>("/api/doctor/alerts?status=open");
        Assert.DoesNotContain(open!, a => a.RelatedId == scan.Id);
        var handled = await doctorClient.GetAs<List<DoctorAlertDto>>("/api/doctor/alerts?status=handled");
        Assert.Contains(handled!, a => a.RelatedId == scan.Id);
    }

    // صفحة 17: رسالة من الدكتور للمريض
    [Fact]
    public async Task Doctor_message_reaches_the_patient()
    {
        var (patient, doctor, patientId) = await LinkedPairAsync();
        var outsider = await _factory.RegisterApprovedDoctorAsync(Api.UniqueEmail("outsider"));

        var sent = await _factory.Authed(doctor.Token).PostAsJsonAsync($"/api/doctor/patients/{patientId}/messages",
            new { text = "محتاج أشوفك في العيادة الأسبوع ده، احجز ميعاد" });
        var blocked = await _factory.Authed(outsider.Token).PostAsJsonAsync($"/api/doctor/patients/{patientId}/messages", new { text = "hi" });

        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, blocked.StatusCode);
        var notes = await _factory.Authed(patient).GetAs<NotificationListDto>("/api/notifications");
        var message = Assert.Single(notes!.Items, n => n.Type == NotificationTypes.DoctorMessage);
        Assert.Equal("محتاج أشوفك في العيادة الأسبوع ده، احجز ميعاد", message.Message);
        Assert.StartsWith("رسالة من د.", message.Title);
    }

    // صفحة 18: تنبيهات مفتوحة وحرجة واتعاملت معاها، وزرار "تم التعامل"
    [Fact]
    public async Task Doctor_alerts_can_be_filtered_and_marked_handled()
    {
        var (patient, doctor, patientId) = await LinkedPairAsync();
        var client = _factory.Authed(patient);
        _factory.Ai.NextSkinRisk = RiskLevel.Emergency;
        (await client.UploadScanAsync(Api.TinyPng)).EnsureSuccessStatusCode();
        _factory.Ai.NextSkinRisk = RiskLevel.Low;
        var lowScan = await (await client.UploadScanAsync(Api.TinyPng)).ReadAs<SkinScanDto>();
        (await client.PostAsync($"/api/skin/scans/{lowScan.Id}/send-to-doctor", null)).EnsureSuccessStatusCode();
        var doctorClient = _factory.Authed(doctor.Token);

        var open = await doctorClient.GetAs<List<DoctorAlertDto>>("/api/doctor/alerts?status=open");
        var critical = await doctorClient.GetAs<List<DoctorAlertDto>>("/api/doctor/alerts?status=critical");
        Assert.Equal(2, open!.Count);
        Assert.Equal(RiskLevel.Emergency, Assert.Single(critical!).RiskLevel);
        Assert.All(open, a => Assert.Equal(patientId, a.PatientId));
        Assert.Equal(2, (await doctorClient.GetAs<DoctorDashboardDto>("/api/doctor/dashboard"))!.OpenAlerts);

        var handle = await doctorClient.PostAsync($"/api/doctor/alerts/{critical![0].Id}/handle", null);

        Assert.Equal(HttpStatusCode.NoContent, handle.StatusCode);
        Assert.Single((await doctorClient.GetAs<List<DoctorAlertDto>>("/api/doctor/alerts?status=open"))!);
        Assert.Single((await doctorClient.GetAs<List<DoctorAlertDto>>("/api/doctor/alerts?status=handled"))!);
        Assert.Equal(1, (await doctorClient.GetAs<DoctorDashboardDto>("/api/doctor/dashboard"))!.OpenAlerts);
    }

    // صفحة 16: سبب المتابعة لكل مريض، و"مراجعة" لو فيه نتايج مستنية الدكتور
    [Fact]
    public async Task Doctor_patient_list_shows_why_each_patient_needs_attention()
    {
        var (patient, doctor, _) = await LinkedPairAsync();
        _factory.Ai.NextSkinRisk = RiskLevel.Medium;
        (await _factory.Authed(patient).UploadScanAsync(Api.TinyPng)).EnsureSuccessStatusCode();

        var list = await _factory.Authed(doctor.Token).GetAs<List<DoctorPatientListItemDto>>("/api/doctor/patients");

        var item = Assert.Single(list!);
        Assert.Equal("إكزيما 78%", item.LatestEventSummary);
        Assert.Equal(RiskLevel.Medium, item.HighestRiskLast7Days);
        Assert.True(item.NeedsReview);
        Assert.Equal(new[] { "ضغط" }, item.ChronicConditions);
        Assert.Equal(1, (await _factory.Authed(doctor.Token).GetAs<DoctorDashboardDto>("/api/doctor/dashboard"))!.ActivityToday);
    }

    // صفحة 8: "احفظ وابعت لدكتورك"
    [Fact]
    public async Task Voice_result_can_be_sent_to_the_doctor()
    {
        var (patient, doctor, _) = await LinkedPairAsync();
        var client = _factory.Authed(patient);
        var session = await (await client.PostAsync("/api/assistant/sessions", null)).ReadAs<AssistantSessionDto>();
        var beforeResult = await client.PostAsync($"/api/assistant/sessions/{session.Id}/send-to-doctor", null);
        (await client.SendVoiceAsync(session.Id)).EnsureSuccessStatusCode();

        var sent = await client.PostAsync($"/api/assistant/sessions/{session.Id}/send-to-doctor", null);

        Assert.Equal(HttpStatusCode.Conflict, beforeResult.StatusCode);
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        var alerts = await _factory.Authed(doctor.Token).GetAs<List<DoctorAlertDto>>("/api/doctor/alerts");
        Assert.Contains(alerts!, a => a.Type == NotificationTypes.AssistantSessionShared && a.RelatedId == session.Id);
    }
}
