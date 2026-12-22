using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Hospital.Core.Basic;
using Hospital.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hospital.EF.Seeds
{
    public static class DefultUser
    {
        public static async Task GenerateAdmin(UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager)
        {
            ApplicationUser user = new ApplicationUser()
            {
                Name = "mr.Admin",
                UserName = "Admin",
                Email = "Admin@gmail.com",
            };
            var admin = await userManager.FindByNameAsync(user.UserName);
            if (admin == null)
            {
                await userManager.CreateAsync(user, "Admin@123");
            }
            else return;

            // Initialize only the new administrator. Preserve subsequent role changes.
            var allRoles = await roleManager.Roles
                .Where(r => r.Name != null).Select(r => r.Name!)
                .ToListAsync();
            admin = await userManager.FindByNameAsync(user.UserName);
            if (admin == null) throw new InvalidOperationException("Unable to initialize the administrator.");

            foreach (var role in allRoles)
            {
                if (!(await userManager.IsInRoleAsync(admin, role)))
                {
                    if (!(await userManager.AddToRoleAsync(admin, role)).Succeeded)
                        throw new InvalidOperationException("Unable to initialize administrator roles.");
                }
            }
        }

        public static async Task SeedPermissionsAsync(RoleManager<ApplicationRole> roleManager, ApplicationRole role, string module)
        {
            var existingClaims = await roleManager.GetClaimsAsync(role);
            var permissions = Permission.GetPermissionsList(module);

            foreach (var perm in permissions)
            {
                if (!existingClaims.Any(c => c.Type == "Permission" && c.Value == perm))
                {
                    await roleManager.AddClaimAsync(role, new Claim("Permission", perm));
                }
            }
        }
        public static async Task SeedAdminAllPermissions(RoleManager<ApplicationRole> roleManager)
        {
            var adminRole = await roleManager.FindByNameAsync("Admin");
            if (adminRole == null) return;

            var existingClaims = await roleManager.GetClaimsAsync(adminRole);

            var modules = Enum.GetNames(typeof(Moduls));

            foreach (var module in modules)
            {
                var permissions = Permission.GetPermissionsList(module);

                foreach (var permission in permissions)
                {
                    if (!existingClaims.Any(c => c.Type == "Permission" && c.Value == permission))
                    {
                        await roleManager.AddClaimAsync(adminRole, new Claim("Permission", permission));
                    }
                }
            }

        }
    }
}
