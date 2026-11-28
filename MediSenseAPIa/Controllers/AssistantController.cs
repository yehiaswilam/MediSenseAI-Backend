using MediSenseAPIa.Data;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using MediSenseAPIa.Services.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Controllers
{
    // المساعد الصوتي: المريض بيبدأ جلسة، ويبعت رسايل (نص أو صوت)،
    // والمساعد بيسأل لحد ما يطلّع تقرير بالخطورة، والدكتور بيراجعه
    [Route("api/assistant/sessions")]
    [Authorize(Roles = nameof(UserRole.Patient))]
    public class AssistantController : AppControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IAiService _ai;
        private readonly FileStorage _files;
        private readonly NotificationService _notifications;

        public AssistantController(AppDbContext db, IAiService ai, FileStorage files, NotificationService notifications)
        {
            _db = db;
            _ai = ai;
            _files = files;
            _notifications = notifications;
        }

        // POST: api/assistant/sessions (بدء جلسة جديدة)
        [HttpPost]
        public async Task<ActionResult<AssistantSessionDto>> Create(CancellationToken cancellationToken)
        {
            var patientId = await _db.Patients
                .Where(p => p.UserId == CurrentUserId)
                .Select(p => p.Id)
                .FirstAsync(cancellationToken);

            var session = new AssistantSession { PatientId = patientId };
            _db.AssistantSessions.Add(session);
            await _db.SaveChangesAsync(cancellationToken);

            return CreatedAtAction(nameof(GetById), new { id = session.Id }, session.ToDto());
        }

        // GET: api/assistant/sessions (كل جلسات المريض)
        [HttpGet]
        public async Task<ActionResult<List<AssistantSessionSummaryDto>>> GetMine(CancellationToken cancellationToken)
        {
            return await _db.AssistantSessions
                .Where(s => s.Patient.UserId == CurrentUserId)
                .OrderByDescending(s => s.CreatedAt)
                .Select(s => new AssistantSessionSummaryDto(s.Id, s.PatientId, s.Status, s.RiskLevel, s.Symptoms, s.Messages.Count,
                    s.CreatedAt, s.EndedAt, s.ReviewedAt))
                .ToListAsync(cancellationToken);
        }

        // POST: api/assistant/sessions/5/send-to-doctor (زرار "احفظ وابعت لدكتورك")
        [HttpPost("{id:int}/send-to-doctor")]
        public async Task<ActionResult<AssistantSessionDto>> SendToDoctor(int id, CancellationToken cancellationToken)
        {
            var session = await LoadSessionAsync(id, cancellationToken);
            if (session == null)
            {
                return NotFound();
            }

            if (session.Status != SessionStatus.Completed || session.RiskLevel == null)
            {
                return Error(StatusCodes.Status409Conflict, "الجلسة لسه مخلصتش، استنى النتيجة الأول.");
            }

            if (session.Patient.Doctor == null)
            {
                return Error(StatusCodes.Status409Conflict, "اربط حسابك بدكتور الأول عشان تبعتله النتيجة.");
            }

            if (session.DoctorNotifiedAt == null)
            {
                _notifications.NotifyDoctor(session.Patient, NotificationTypes.AssistantSessionShared, "مريض بعتلك تحليل أعراض",
                    $"{Mappings.VoiceSummary(session.Symptoms)} (خطورة {NotificationService.RiskText(session.RiskLevel.Value)}).",
                    session.Id, session.RiskLevel);
                session.DoctorNotifiedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(cancellationToken);
            }

            return session.ToDto();
        }

        // GET: api/assistant/sessions/5 (الجلسة بكل رسايلها والتقرير)
        [HttpGet("{id:int}")]
        public async Task<ActionResult<AssistantSessionDto>> GetById(int id, CancellationToken cancellationToken)
        {
            var session = await LoadSessionAsync(id, cancellationToken);
            return session == null ? NotFound() : session.ToDto();
        }

        // POST: api/assistant/sessions/5/messages (رسالة نص)
        [HttpPost("{id:int}/messages")]
        public async Task<ActionResult<AssistantTurnDto>> SendMessage(int id, SendAssistantMessageRequest request, CancellationToken cancellationToken)
        {
            var session = await LoadSessionAsync(id, cancellationToken);
            if (session == null)
            {
                return NotFound();
            }

            if (session.Status == SessionStatus.Completed)
            {
                return Error(StatusCodes.Status409Conflict, "الجلسة دي خلصت. ابدأ جلسة جديدة.");
            }

            var text = request.Text.Trim();
            var reply = await _ai.ChatAsync(BuildChatRequest(session, text), cancellationToken);
            return await SaveTurnAsync(session, text, audioPath: null, reply, cancellationToken);
        }

        // POST: api/assistant/sessions/5/voice (رسالة صوتية، multipart/form-data والصوت في حقل audio)
        [HttpPost("{id:int}/voice")]
        [Consumes("multipart/form-data")]
        public async Task<ActionResult<AssistantTurnDto>> SendVoice(int id, [FromForm] SendAssistantVoiceRequest request, CancellationToken cancellationToken)
        {
            var audioError = UploadRules.ValidateAudio(request.Audio);
            if (audioError != null)
            {
                return FieldError(nameof(request.Audio), audioError);
            }

            var session = await LoadSessionAsync(id, cancellationToken);
            if (session == null)
            {
                return NotFound();
            }

            if (session.Status == SessionStatus.Completed)
            {
                return Error(StatusCodes.Status409Conflict, "الجلسة دي خلصت. ابدأ جلسة جديدة.");
            }

            var audio = request.Audio!;
            var extension = UploadRules.NormalizedExtension(audio);

            string audioPath;
            await using (var stream = audio.OpenReadStream())
            {
                audioPath = await _files.SaveAsync(stream, "audio", extension, cancellationToken);
            }

            AssistantReplyResult reply;
            try
            {
                // الـ AI بياخد الصوت + الرسايل اللي فاتت، ويرجّع النص اللي في الصوت ورده عليه
                await using var stream = audio.OpenReadStream();
                reply = await _ai.ChatWithVoiceAsync(stream, $"voice{extension}", UploadRules.ContentTypeFor(audioPath),
                    BuildChatRequest(session, newPatientText: null), cancellationToken);
            }
            catch
            {
                _files.Delete(audioPath);
                throw;
            }

            var transcript = string.IsNullOrWhiteSpace(reply.Transcript) ? "(رسالة صوتية)" : reply.Transcript.Trim();
            return await SaveTurnAsync(session, transcript, audioPath, reply, cancellationToken);
        }

        // رسالة المريض ورد المساعد بيتحفظوا مع بعض بعد ما الـ AI يرد،
        // فلو الـ AI واقع مفيش رسالة بتتحفظ من غير رد
        private async Task<ActionResult<AssistantTurnDto>> SaveTurnAsync(AssistantSession session, string patientText,
            string? audioPath, AssistantReplyResult reply, CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            var patientMessage = new AssistantMessage
            {
                Sender = MessageSender.Patient,
                Content = patientText,
                AudioPath = audioPath,
                CreatedAt = now,
            };
            var assistantMessage = new AssistantMessage
            {
                Sender = MessageSender.Assistant,
                Content = reply.Reply,
                CreatedAt = now.AddMilliseconds(1),
            };
            session.Messages.Add(patientMessage);
            session.Messages.Add(assistantMessage);

            if (reply.IsFinal)
            {
                session.Status = SessionStatus.Completed;
                session.RiskLevel = reply.RiskLevel ?? RiskLevel.Low;
                session.Symptoms = reply.Symptoms.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().ToList();
                session.Advice = reply.Advice;
                session.Report = reply.Report;
                session.AiResponseJson = reply.RawJson;
                session.EndedAt = now;
            }

            await _db.SaveChangesAsync(cancellationToken);

            if (reply.IsFinal && session.RiskLevel is RiskLevel risk
                && _notifications.NotifyDoctorIfHighRisk(session.Patient, risk, NotificationTypes.HighRiskAssistantSession,
                    $"تحليل أعراض: {Mappings.VoiceSummary(session.Symptoms)} (خطورة {NotificationService.RiskText(risk)}).", session.Id))
            {
                session.DoctorNotifiedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(cancellationToken);
            }

            return new AssistantTurnDto(patientMessage.ToDto(), assistantMessage.ToDto(), session.Status, session.RiskLevel,
                session.Symptoms, session.Advice, session.Report);
        }

        private static AssistantChatRequest BuildChatRequest(AssistantSession session, string? newPatientText)
        {
            var messages = session.Messages
                .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
                .Select(m => new ChatMessage(m.Sender == MessageSender.Patient ? "patient" : "assistant", m.Content))
                .ToList();

            if (newPatientText != null)
            {
                messages.Add(new ChatMessage("patient", newPatientText));
            }

            return new AssistantChatRequest(messages, PatientContext.From(session.Patient));
        }

        private Task<AssistantSession?> LoadSessionAsync(int id, CancellationToken cancellationToken)
        {
            return _db.AssistantSessions
                .Include(s => s.Messages)
                .Include(s => s.Patient).ThenInclude(p => p.User)
                .Include(s => s.Patient).ThenInclude(p => p.Doctor)
                .FirstOrDefaultAsync(s => s.Id == id && s.Patient.UserId == CurrentUserId, cancellationToken);
        }
    }
}
