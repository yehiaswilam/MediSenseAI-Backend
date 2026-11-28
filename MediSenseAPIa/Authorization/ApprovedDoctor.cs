using MediSenseAPIa.Data;
using MediSenseAPIa.Models;
using MediSenseAPIa.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace MediSenseAPIa.Authorization
{
    public static class Policies
    {
        public const string ApprovedDoctor = "ApprovedDoctor";
    }

    public class ApprovedDoctorRequirement : IAuthorizationRequirement
    {
    }

    // الفرق بين [Authorize(Roles = "Doctor")] والـ policy دي:
    // - Roles بتشوف الدور اللي جوه الـ token بس
    // - الـ policy دي بتتأكد من الداتابيز إن الأدمن وافق على الدكتور
    // ليه من الداتابيز مش من الـ token؟ الـ token صالح 7 أيام. لو الموافقة جوّاه،
    // الدكتور هيضطر يعمل دخول تاني بعد الموافقة، ولو اترفض هيفضل شغّال.
    // التشيك من الداتابيز بيطبّق قرار الأدمن فورًا.
    public class ApprovedDoctorHandler : AuthorizationHandler<ApprovedDoctorRequirement>
    {
        private readonly AppDbContext _db;

        public ApprovedDoctorHandler(AppDbContext db)
        {
            _db = db;
        }

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, ApprovedDoctorRequirement requirement)
        {
            if (!context.User.IsInRole(nameof(UserRole.Doctor)))
            {
                return;
            }

            var userId = context.User.GetUserId();
            var isApproved = await _db.Doctors.AnyAsync(d => d.UserId == userId && d.Status == DoctorStatus.Approved);
            if (isApproved)
            {
                context.Succeed(requirement);
            }
        }
    }
}
