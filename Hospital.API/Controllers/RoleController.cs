using System.Security.Claims;
using Hospital.Core.Basic;
using Hospital.EF.Data;
using Microsoft.EntityFrameworkCore;
using Hospital.Core.DTO.Authorize;
using Hospital.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Hospital.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class RoleController : ControllerBase
    {
        private readonly ApplicationDbContext context;
        private static readonly string[] ReservedRoles = { "Admin", "Doctor", "Patient", "Accountant", "Staff" };
        private readonly RoleManager<ApplicationRole> roleManager;
        private readonly UserManager<ApplicationUser> userManager;
        private readonly IStringLocalizer<RoleController> localizer;
        public RoleController(RoleManager<ApplicationRole> roleManager, UserManager<ApplicationUser> userManager, IStringLocalizer<RoleController> localizer, ApplicationDbContext context)
        {
            this.roleManager = roleManager;
            this.userManager = userManager;
            this.localizer = localizer;
            this.context = context;
        }
        [HttpGet]
        [Authorize(Roles = "Admin", Policy = "Permission.Roles.View")]
        public IActionResult getall()
        {
            var roles = roleManager.Roles.ToList();
            List<RoleDTO> roleDTOs = new List<RoleDTO>();
            foreach (var role in roles)
            {
                roleDTOs.Add(new RoleDTO { Id = role.Id, Name = role.Name! });
            }
            return Ok(roleDTOs);
        }
        [HttpPost]
        [Authorize(Roles = "Admin", Policy = "Permission.Roles.Create")]
        public async Task<IActionResult> CreateRole([FromBody] CreateRoleDTO roleDTO)
        {
            if (ModelState.IsValid)
            {
                var roleExist = await roleManager.RoleExistsAsync(roleDTO.Name);
                if (roleExist)
                    return BadRequest(localizer["roleexists"].Value);
                ApplicationRole role = new ApplicationRole
                {
                    Name = roleDTO.Name
                };
                var result = await roleManager.CreateAsync(role);
                if (result.Succeeded)
                {
                    return Ok(localizer["rolecreated"].Value);
                }
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
                return BadRequest(ModelState);
            }
            return BadRequest(ModelState);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Roles.Edit")]
        public async Task<IActionResult> UpdateRole(int id, [FromBody] RoleDTO roleDTO)
        {
            if (ModelState.IsValid)
            {

                var existingRole = await roleManager.FindByIdAsync(id.ToString());
                if (existingRole == null)
                {
                    return NotFound(localizer["rolenotfound"].Value);
                }
                if (roleDTO.Id != id) return BadRequest("Shoud match id with the curent filed");
                if (ReservedRoles.Contains(existingRole.Name, StringComparer.OrdinalIgnoreCase))
                return Conflict(localizer["roleinuse"].Value);
            existingRole.Name = roleDTO.Name;
                var result = await roleManager.UpdateAsync(existingRole);
                if (result.Succeeded)
                {
                    return Ok(localizer["roleupdated"].Value);
                }
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
                return BadRequest(ModelState);
            }
            return BadRequest(ModelState);
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Roles.Delete")]
        public async Task<IActionResult> DeleteRole(string id)
        {
            var existingRole = await roleManager.FindByIdAsync(id); // get role
            if (existingRole == null)
            {
                return NotFound(localizer["rolenotfound"].Value);
            }
            // Check if any user uses this role
            if (ReservedRoles.Contains(existingRole.Name, StringComparer.OrdinalIgnoreCase) ||
                (await userManager.GetUsersInRoleAsync(existingRole.Name!)).Any())
            {
                return BadRequest(localizer["roleinuse"].Value);
            }

            var result = await roleManager.DeleteAsync(existingRole);
            if (result.Succeeded)
            {
                return Ok(localizer["roledeleted"].Value);
            }
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return BadRequest(ModelState);
        }


        [HttpGet("ManageRoles/{userId}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Users.View")]
        public async Task<IActionResult> ManageUserRoles(string userId)
        {
            var user = await userManager.FindByIdAsync(userId);
            if (user == null)
                return NotFound(localizer["usernotfound"].Value);

            var allRoles = roleManager.Roles.ToList(); // get all roles in the system

            var userRoles = await userManager.GetRolesAsync(user); // get roles for specific user admin for exmple taken all roles

            var roleProps = allRoles.Select(r => new Rolepropertie
            {
                Id = r.Id,
                RoleName = r.Name!,
                isselected = userRoles.Contains(r.Name!)
            }).ToList();

            var response = new UserRoleClams
            {
                UserId = user.Id,
                UserName = user.UserName!,
                Roleproperties = roleProps
            };

            return Ok(response);
        }

        [HttpPost("ManageRoles/{userId}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Users.Edit")]
        public async Task<IActionResult> ManageUserRoles(string userId, [FromBody] UserRoleClamsUpdate dto)
        {
            var user = await userManager.FindByIdAsync(userId);
            if (user == null)
                return NotFound(localizer["usernotfound"].Value);
            if (dto.Roleproperties == null || dto.Roleproperties.Any(r => r == null))
                return BadRequest(localizer["badRequest"].Value);
            var selected = dto.Roleproperties.Where(r => r.isselected).Select(r => r.RoleName).Distinct().ToArray();
            await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var known = await roleManager.Roles.Select(r => r.Name).ToListAsync();
            if (selected.Any(name => string.IsNullOrWhiteSpace(name) || !known.Contains(name)))
                return BadRequest(localizer["rolenotfound"].Value);

            var current = await userManager.GetRolesAsync(user);
            var remove = current.Except(selected).ToArray();
            var add = selected.Except(current).ToArray();
            if (remove.Contains("Admin"))
            {
                var admins = await userManager.GetUsersInRoleAsync("Admin");
                if (!admins.Any(a => a.Id != user.Id && a.EmailConfirmed &&
                    (!a.LockoutEnabled || a.LockoutEnd == null || a.LockoutEnd <= DateTimeOffset.UtcNow)))
                    return Conflict(localizer["roleinuse"].Value);
            }

            if (remove.Length > 0 && !(await userManager.RemoveFromRolesAsync(user, remove)).Succeeded)
                return BadRequest(localizer["cannotremoveroles"].Value);
            if (add.Length > 0 && !(await userManager.AddToRolesAsync(user, add)).Succeeded)
                return BadRequest(localizer["cannotaddroles"].Value);

            await transaction.CommitAsync();
            return Ok(localizer["rolesupdated"].Value);
        }


        [HttpGet("Permission/{roleId}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Roles.View")]
        public async Task<IActionResult> GetPermissions(string roleId)
        {
            var role = await roleManager.FindByIdAsync(roleId);
            if (role == null) return NotFound(localizer["rolenotfound"].Value);

            var roleClaims = await roleManager.GetClaimsAsync(role);
            var allPermissions = await Permission.GetAllPermissions(roleManager);

            var response = allPermissions.Select(p => new PermetionProperties
            {
                PermetionName = p,
                isselected = roleClaims.Any(c => c.Type == "Permission" && c.Value == p)
            });

            return Ok(new
            {
                roleId = role.Id,
                roleName = role.Name,
                permissions = response
            });
        }

        [HttpPost("Permission/{roleId}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Roles.Edit")]
        public async Task<IActionResult> UpdatePermissions(string roleId, [FromBody] List<PermetionProperties> permissions)
        {
            var role = await roleManager.FindByIdAsync(roleId);
            if (role == null) return NotFound(localizer["rolenotfound"].Value);

            var allowed = await Permission.GetAllPermissions(roleManager);
            if (permissions.Any(p => p == null || !allowed.Contains(p.PermetionName)))
                return BadRequest(localizer["badRequest"].Value);

            var selectedPermissions = permissions.Where(p => p.isselected)
                .Select(p => p.PermetionName).Distinct().ToList();
            if (role.Name == "Admin" && !selectedPermissions.Contains("Permission.Roles.Edit"))
                return Conflict("Retain permission to manage administrator access");
            await using var transaction = await context.Database.BeginTransactionAsync();
            var current = (await roleManager.GetClaimsAsync(role)).Where(c => c.Type == "Permission").ToList();
            foreach (var claim in current.Where(c => !selectedPermissions.Contains(c.Value)))
                if (!(await roleManager.RemoveClaimAsync(role, claim)).Succeeded)
                    return Conflict(localizer["badRequest"].Value);

            foreach (var name in selectedPermissions.Except(current.Select(c => c.Value)))
                if (!(await roleManager.AddClaimAsync(role, new Claim("Permission", name))).Succeeded)
                    return Conflict(localizer["badRequest"].Value);

            await transaction.CommitAsync();
            return Ok(new
            {
                message = localizer["permissionsupdated"].Value,
                roleId = role.Id,
                roleName = role.Name,
                appliedPermissions = selectedPermissions
            });
        }
    }
}
