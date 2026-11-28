using System.Text.Json;
using MediSenseAPIa.Services.Ai;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MediSenseAPIa.Infrastructure
{
    // لو خدمة الـ AI واقعة: الـ API مش بيقع، بيرجّع 503 برسالة عربي واضحة،
    // وباقي التطبيق (الحسابات، السجل، الداشبورد) شغّال عادي
    public class AiUnavailableExceptionHandler : IExceptionHandler
    {
        public const string Message = "خدمة التحليل بالذكاء الاصطناعي مش متاحة دلوقتي. جرّب تاني بعد شوية.";

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            if (exception is not AiServiceUnavailableException)
            {
                return false;
            }

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Service Unavailable",
                Detail = Message,
            };

            httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await httpContext.Response.WriteAsJsonAsync(problem, (JsonSerializerOptions?)null, "application/problem+json", cancellationToken);
            return true;
        }
    }
}
