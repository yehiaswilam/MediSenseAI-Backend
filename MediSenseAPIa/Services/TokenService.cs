using System.Text;
using MediSenseAPIa.Dtos;
using MediSenseAPIa.Models;
using MediSenseAPIa.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MediSenseAPIa.Services
{
    // بيعمل الـ JWT اللي التطبيق بيبعته مع كل طلب في Authorization: Bearer <token>
    public class TokenService
    {
        private readonly JwtOptions _options;

        public TokenService(IOptions<JwtOptions> options)
        {
            _options = options.Value;
        }

        public AuthResponse CreateAuthResponse(User user)
        {
            var expiresAt = DateTime.UtcNow.AddDays(_options.ExpiryDays);

            var descriptor = new SecurityTokenDescriptor
            {
                Issuer = _options.Issuer,
                Audience = _options.Audience,
                Expires = expiresAt,
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key)),
                    SecurityAlgorithms.HmacSha256),

                // الـ token فيه رقم اليوزر ودوره بس. موافقة الدكتور مش جوّاه،
                // بتتشيك من الداتابيز في كل طلب (شوف ApprovedDoctorHandler)
                Claims = new Dictionary<string, object>
                {
                    [AppClaims.UserId] = user.Id.ToString(),
                    [AppClaims.Email] = user.Email,
                    [AppClaims.Name] = user.FullName,
                    [AppClaims.Role] = user.Role.ToString(),
                },
            };

            var token = new JsonWebTokenHandler().CreateToken(descriptor);
            return new AuthResponse(token, expiresAt, user.ToDto());
        }
    }
}
