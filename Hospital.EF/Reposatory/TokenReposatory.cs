using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Hospital.Core.IReposatory;
using Hospital.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Hospital.EF.Reposatory
{
    public class TokenReposatory : ITokenReposatory
    {
        private readonly IConfiguration config;
        public TokenReposatory(IConfiguration config)
        {
            this.config = config;
        }
        public async Task<string> GenerateJwtToken(ApplicationUser user, UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager)
        {
            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.UserName!),
                new Claim("sessionVersion", SessionVersion(user)),
            };

            var roles = await userManager.GetRolesAsync(user);

            //claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));

                // Load the Role from DB
                var roleEntity = await roleManager.FindByNameAsync(role);

                if (roleEntity != null)
                {
                    // 2️⃣ Load Permissions assigned to this role
                    var roleClaims = await roleManager.GetClaimsAsync(roleEntity);

                    foreach (var rc in roleClaims.Where(c => c.Type == "Permission"))
                    {
                        claims.Add(new Claim("Permission", rc.Value));
                    }
                }
            }

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(config["JWT:SigningKey"] ?? throw new InvalidOperationException("Missing JWT signing key"))
            );

            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: config["JWT:ValidIssuerIP"],
                audience: config["JWT:ValidAudienceIP"],
                expires: DateTime.UtcNow.AddHours(1),
                claims: claims,
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
        public static string SessionVersion(ApplicationUser user) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.SecurityStamp!)));

        public RefreshToken GenerateRefreshToken()
        {
            var random = new byte[32];
            using var generator = RandomNumberGenerator.Create();
            generator.GetBytes(random);

            return new RefreshToken
            {
                Token = Convert.ToBase64String(random),
                CreatedOn = DateTime.UtcNow,
                ExpireOn = DateTime.UtcNow.AddDays(10)
            };
        }
        public async Task<bool> RevokeRefreshTokenAsync(string token, UserManager<ApplicationUser> userManager)
        {
            if (token.Contains(':')) return false;
            var digest = RefreshToken.Digest(token);
            var user = await userManager.Users
                .Include(u => u.RefreshTokens)
                .SingleOrDefaultAsync(u => u.RefreshTokens.Any(t => t.Token == digest || t.Token == token));

            if (user == null)
                return false;

            var refreshToken = user.RefreshTokens.FirstOrDefault(t => t.Token == digest || t.Token == token);

            if (refreshToken == null || !refreshToken.IsActive)
                return false;

            refreshToken.RevokedOn = DateTime.UtcNow;

            var result = await userManager.UpdateAsync(user);

            return result.Succeeded;
        }
    }
}
