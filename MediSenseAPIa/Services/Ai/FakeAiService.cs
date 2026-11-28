using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MediSenseAPIa.Models;

namespace MediSenseAPIa.Services.Ai
{
    // خدمة AI وهمية للتجربة لحد ما خدمة Python تجهز (Ai:UseFake = true).
    // النتايج مش تشخيص حقيقي، بس شكلها زي ردود الخدمة الحقيقية بالظبط
    public partial class FakeAiService : IAiService
    {
        private static readonly (string Label, string LabelAr, RiskLevel Risk)[] SkinConditions =
        {
            ("Benign nevus", "شامة حميدة", RiskLevel.Low),
            ("Eczema", "إكزيما", RiskLevel.Medium),
            ("Basal cell carcinoma", "سرطان الخلايا القاعدية", RiskLevel.High),
            ("Melanoma", "ميلانوما", RiskLevel.Emergency),
        };

        private static readonly (string Label, string LabelAr)[] OtherConditions =
        {
            ("Dermatitis", "التهاب جلد تلامسي"),
            ("Psoriasis", "صدفية"),
        };

        private static readonly string[] FollowUpQuestions =
        {
            "من إمتى بدأت الأعراض دي؟",
            "هل الأعراض بتزيد في وقت معيّن من اليوم أو مع المجهود؟",
            "هل بتاخد أي أدوية دلوقتي؟",
        };

        private static readonly string[] EmergencyWords =
        {
            "ألم في الصدر", "الم في الصدر", "وجع في صدري", "ضيق تنفس", "ضيق في التنفس", "مش قادر اتنفس", "إغماء", "اغماء",
            "chest pain", "can't breathe", "fainted",
        };

        private static readonly (string[] Words, string Symptom)[] SymptomWords =
        {
            (new[] { "صداع", "headache" }, "صداع"),
            (new[] { "سخون", "حرارة", "حراره", "fever" }, "سخونية"),
            (new[] { "كحة ناشفة", "كحه ناشفه" }, "كحة ناشفة"),
            (new[] { "كحة", "كحه", "cough" }, "كحة"),
            (new[] { "دوخة", "دوخه", "dizz" }, "دوخة"),
            (new[] { "ألم في الصدر", "الم في الصدر", "وجع في صدري", "chest pain" }, "ألم في الصدر"),
            (new[] { "ضيق تنفس", "ضيق في التنفس", "مش قادر اتنفس" }, "ضيق تنفس"),
            (new[] { "ترجيع", "قيء", "استفراغ" }, "ترجيع"),
            (new[] { "إسهال", "اسهال" }, "إسهال"),
        };

        public async Task<SkinAnalysisResult> AnalyzeSkinAsync(Stream image, string fileName, string contentType, CancellationToken cancellationToken)
        {
            // نفس الصورة بتدّي نفس النتيجة دايمًا
            var hash = await SHA256.HashDataAsync(image, cancellationToken);
            var (label, labelAr, risk) = SkinConditions[hash[0] % SkinConditions.Length];

            var confidence = Math.Round(0.70 + hash[1] % 25 / 100.0, 2);
            var second = Math.Round((1 - confidence) * 0.7, 2);
            var third = Math.Round(1 - confidence - second, 2);

            var result = new SkinAnalysisResult
            {
                Condition = label,
                ConditionAr = labelAr,
                Confidence = confidence,
                RiskLevel = risk,
                TopPredictions = new List<PredictionResult>
                {
                    new(label, labelAr, confidence),
                    new(OtherConditions[0].Label, OtherConditions[0].LabelAr, second),
                    new(OtherConditions[1].Label, OtherConditions[1].LabelAr, third),
                },
                Recommendation = risk switch
                {
                    RiskLevel.Low => "مفيش داعي للقلق، بس تابع لو شكلها اتغيّر.",
                    RiskLevel.Medium => "يُفضّل متابعة مع دكتور جلدية.",
                    RiskLevel.High => "لازم تكشف عند دكتور جلدية في أقرب وقت.",
                    _ => "اكشف عند دكتور جلدية فورًا.",
                },
            };
            return result with { RawJson = Serialize(result) };
        }

        public Task<VitalsAssessmentResult> AssessVitalsAsync(VitalsAssessmentRequest request, CancellationToken cancellationToken)
        {
            var reading = request.Reading;
            var findings = new List<string>();
            var risk = RiskLevel.Low;

            void Flag(RiskLevel level, string finding)
            {
                findings.Add(finding);
                if (level > risk)
                {
                    risk = level;
                }
            }

            if (reading.OxygenSaturation < 90) Flag(RiskLevel.Emergency, "نسبة الأكسجين واطية جدًا");
            else if (reading.OxygenSaturation < 94) Flag(RiskLevel.Medium, "نسبة الأكسجين أقل من الطبيعي");

            if (reading.SystolicPressure >= 180 || reading.DiastolicPressure >= 120) Flag(RiskLevel.Emergency, "الضغط عالي جدًا");
            else if (reading.SystolicPressure >= 140 || reading.DiastolicPressure >= 90) Flag(RiskLevel.High, "الضغط عالي");
            else if (reading.SystolicPressure < 90 || reading.DiastolicPressure < 60) Flag(RiskLevel.Medium, "الضغط واطي");

            if (reading.HeartRate > 130 || reading.HeartRate < 40) Flag(RiskLevel.High, "النبض مش طبيعي");
            else if (reading.HeartRate > 100 || reading.HeartRate < 50) Flag(RiskLevel.Medium, "النبض برّه المعدل الطبيعي");

            if (reading.Temperature >= 39.5) Flag(RiskLevel.High, "حرارة عالية");
            else if (reading.Temperature >= 38) Flag(RiskLevel.Medium, "فيه حرارة");

            if (reading.BloodSugar > 300 || reading.BloodSugar < 54) Flag(RiskLevel.High, "السكر مش طبيعي");
            else if (reading.BloodSugar > 180 || reading.BloodSugar < 70) Flag(RiskLevel.Medium, "السكر برّه المعدل الطبيعي");

            var history = request.History;
            var unusual =
                IsUnusual(reading.HeartRate, history.Select(h => (double?)h.HeartRate)) ||
                IsUnusual(reading.SystolicPressure, history.Select(h => (double?)h.SystolicPressure)) ||
                IsUnusual(reading.BloodSugar, history.Select(h => h.BloodSugar)) ||
                IsUnusual(reading.OxygenSaturation, history.Select(h => (double?)h.OxygenSaturation));

            // تحليل النمط: القراءة دي مع اللي قبلها بالترتيب الزمني
            var series = history.Append(reading).OrderBy(v => v.RecordedAt).ToList();
            var trendAlert = TrendAlert(series);
            if (trendAlert != null && risk < RiskLevel.Medium)
            {
                risk = RiskLevel.Medium;
            }

            var assessment = findings.Count == 0 ? "القياسات في المعدل الطبيعي." : string.Join("، ", findings) + ".";
            if (unusual)
            {
                assessment += " القياس ده مختلف عن المعتاد بالنسبة لك.";
            }

            var result = new VitalsAssessmentResult
            {
                Assessment = assessment,
                RiskLevel = risk,
                IsUnusualForPatient = unusual,
                TrendAlert = trendAlert,
            };
            return Task.FromResult(result with { RawJson = Serialize(result) });
        }

        public Task<AssistantReplyResult> ChatAsync(AssistantChatRequest request, CancellationToken cancellationToken)
        {
            return Task.FromResult(ChatReply(request.Messages));
        }

        // الصوت: تسجيلة واحدة ← النتيجة على طول (زي شاشة "احكي أعراضك" في التصميم)
        public Task<AssistantReplyResult> ChatWithVoiceAsync(Stream audio, string fileName, string contentType, AssistantChatRequest request, CancellationToken cancellationToken)
        {
            const string transcript = "عندي صداع وسخونية من امبارح، وكحة ناشفة";
            var complaints = request.Messages.Where(m => m.Role == "patient").Select(m => m.Content).Append(transcript).ToList();
            var result = FinalReply(complaints, transcript);
            return Task.FromResult(result with { RawJson = Serialize(result) });
        }

        private static AssistantReplyResult ChatReply(IReadOnlyList<ChatMessage> messages)
        {
            var complaints = messages.Where(m => m.Role == "patient").Select(m => m.Content).ToList();
            var last = complaints.LastOrDefault() ?? string.Empty;

            AssistantReplyResult result;
            if (IsEmergency(last) || complaints.Count > FollowUpQuestions.Length)
            {
                result = FinalReply(complaints, transcript: null);
            }
            else
            {
                result = new AssistantReplyResult { Reply = FollowUpQuestions[Math.Max(0, complaints.Count - 1)] };
            }

            return result with { RawJson = Serialize(result) };
        }

        private static AssistantReplyResult FinalReply(List<string> complaints, string? transcript)
        {
            var allText = string.Join(" ", complaints);
            var symptoms = ExtractSymptoms(allText);

            var risk = IsEmergency(allText) ? RiskLevel.Emergency
                : symptoms.Contains("سخونية") || symptoms.Count >= 4 ? RiskLevel.Medium
                : RiskLevel.Low;

            var (reply, advice) = risk switch
            {
                RiskLevel.Emergency => ("الأعراض دي ممكن تكون خطيرة. لو الألم شديد أو مستمر اتصل بالإسعاف (123) فورًا. دكتورك اتبلّغ.",
                    "اتصل بالإسعاف (123) فورًا لو الألم شديد أو مستمر."),
                RiskLevel.Medium => ("شكرًا. جهّزت نتيجة بالأعراض اللي وصفتها.",
                    "لو الأعراض زادت أو استمرت، كلّم دكتورك. النتيجة فحص أولي ومش تشخيص."),
                _ => ("شكرًا. جهّزت نتيجة بالأعراض اللي وصفتها.",
                    "ارتاح واشرب سوايل كتير، ولو الأعراض زادت كلّم دكتورك."),
            };

            return new AssistantReplyResult
            {
                Transcript = transcript,
                Reply = reply,
                IsFinal = true,
                RiskLevel = risk,
                Symptoms = symptoms,
                Advice = advice,
                Report = $"تقرير تجريبي (مش تشخيص حقيقي)\nمستوى الخطورة: {risk}\nالأعراض: {string.Join("، ", symptoms)}\nكلام المريض:\n- "
                         + string.Join("\n- ", complaints),
            };
        }

        private static List<string> ExtractSymptoms(string text)
        {
            var symptoms = SymptomWords
                .Where(entry => entry.Words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .Select(entry => entry.Symptom)
                .ToList();

            if (symptoms.Contains("كحة ناشفة"))
            {
                symptoms.Remove("كحة");
            }

            var duration = Duration().Match(text);
            if (duration.Success)
            {
                symptoms.Add(duration.Value);
            }

            return symptoms;
        }

        private static bool IsEmergency(string text) =>
            EmergencyWords.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

        private static string? TrendAlert(List<VitalValues> series)
        {
            var oxygen = LastValues(series, v => v.OxygenSaturation, 6);
            if (oxygen.Count == 6 && IsFalling(oxygen) && oxygen[0] - oxygen[^1] >= 2)
            {
                return "نسبة الأكسجين بتقل في آخر 6 قراءات";
            }

            var systolic = LastValues(series, v => v.SystolicPressure, 6);
            if (systolic.Count == 6 && IsRising(systolic) && systolic[^1] - systolic[0] >= 10)
            {
                return "الضغط بيزيد في آخر 6 قراءات";
            }

            var heartRate = LastValues(series, v => v.HeartRate, 3);
            if (heartRate.Count == 3 && heartRate.All(h => h > 110 || h < 45))
            {
                return "نمط غير طبيعي في النبض في آخر 3 قراءات";
            }

            return null;
        }

        private static List<double> LastValues(List<VitalValues> series, Func<VitalValues, double?> selector, int count) =>
            series.Select(selector).Where(v => v.HasValue).Select(v => v!.Value).TakeLast(count).ToList();

        private static bool IsFalling(List<double> values) => values.Zip(values.Skip(1)).All(pair => pair.Second <= pair.First);

        private static bool IsRising(List<double> values) => values.Zip(values.Skip(1)).All(pair => pair.Second >= pair.First);

        private static bool IsUnusual(double? value, IEnumerable<double?> history)
        {
            var previous = history.Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (value == null || previous.Count < 3)
            {
                return false;
            }

            var average = previous.Average();
            return average > 0 && Math.Abs(value.Value - average) / average > 0.25;
        }

        private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, HttpAiService.JsonOptions);

        [GeneratedRegex("من (امبارح|إمبارح|يوم|يومين|[0-9]+ (أيام|ايام)|أسبوع|اسبوع)")]
        private static partial Regex Duration();
    }
}
