using System.Security.Claims;

namespace MediSenseAPIa.Services
{
    // أسماء الـ claims اللي جوه الـ JWT
    public static class AppClaims
    {
        public const string UserId = "sub";
        public const string Email = "email";
        public const string Name = "name";
        public const string Role = "role";

        public static int GetUserId(this ClaimsPrincipal user)
        {
            var value = user.FindFirstValue(UserId);
            return int.TryParse(value, out var id)
                ? id
                : throw new InvalidOperationException("The token has no user id.");
        }
    }
}
