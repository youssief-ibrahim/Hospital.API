using System.Security.Claims;
using Hospital.EF.Data;
using Hospital.EF.Reposatory;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace Hospital.API.Filtter
{
    public static class ValidateSession
    {
        public static async Task CheckAsync(TokenValidatedContext context)
        {
            var principal = context.Principal;
            if (principal == null || !int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
            {
                context.Fail("Invalid user");
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var cancellation = context.HttpContext.RequestAborted;
            var user = await db.Users.AsNoTracking().IgnoreAutoIncludes()
                .SingleOrDefaultAsync(u => u.Id == id, cancellation);

            // Pre-upgrade JWTs have no version. Still check current roles and permissions until expiry.
            var version = principal.FindFirstValue("sessionVersion");
            if (user == null || !user.EmailConfirmed || (user.LockoutEnabled && user.LockoutEnd > DateTimeOffset.UtcNow) ||
                (version != null && version != TokenReposatory.SessionVersion(user)))
            {
                context.Fail("Inactive session");
                return;
            }

            var grants = await (from membership in db.UserRoles
                                join role in db.Roles on membership.RoleId equals role.Id
                                join claim in db.RoleClaims.Where(c => c.ClaimType == "Permission")
                                    on role.Id equals claim.RoleId into claims
                                from claim in claims.DefaultIfEmpty()
                                where membership.UserId == id
                                select new { role.Name, claim.ClaimValue }).ToListAsync(cancellation);

            var roles = principal.FindAll(ClaimTypes.Role).Select(c => c.Value).ToHashSet();
            var permissions = principal.FindAll("Permission").Select(c => c.Value).ToHashSet();
            if (!roles.SetEquals(grants.Select(g => g.Name)) ||
                !permissions.SetEquals(grants.Select(g => g.ClaimValue).Where(v => v != null)))
                context.Fail("Authorization changed");
        }
    }
}
