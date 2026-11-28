using MediSenseAPIa.Services;
using Microsoft.AspNetCore.Mvc;

namespace MediSenseAPIa.Controllers
{
    // حاجات مشتركة بين كل الـ controllers
    [ApiController]
    public abstract class AppControllerBase : ControllerBase
    {
        // رقم اليوزر اللي عامل دخول (من الـ token)
        protected int CurrentUserId => User.GetUserId();

        // كل الأخطاء بترجع بنفس الشكل: { "status": 400, "detail": "رسالة للمستخدم" }
        protected ObjectResult Error(int statusCode, string message)
        {
            return Problem(detail: message, statusCode: statusCode);
        }

        // خطأ مربوط بحقل معيّن، بنفس شكل أخطاء الـ validation العادية
        protected ActionResult FieldError(string field, string message)
        {
            ModelState.AddModelError(field, message);
            return ValidationProblem(ModelState);
        }

        protected static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

        // بينضّف قايمة زي الأمراض المزمنة: يشيل الفاضي والمكرر، وكل عنصر أقل من 50 حرف
        protected static bool TryCleanList(IEnumerable<string>? items, out List<string> cleaned)
        {
            cleaned = (items ?? Enumerable.Empty<string>())
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .Distinct()
                .ToList();

            return cleaned.All(item => item.Length <= 50);
        }

        // أي وقت جاي من التطبيق بنحوّله UTC. لو جه من غير توقيت بنعتبره UTC
        protected static DateTime AsUtc(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
    }
}
