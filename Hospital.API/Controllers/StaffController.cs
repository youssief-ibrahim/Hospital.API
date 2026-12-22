using System.Security.Claims;
using AutoMapper;
using Hospital.Core.DTO.Staff;
using Hospital.Core.IReposatory;
using Hospital.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace Hospital.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class StaffController : ControllerBase
    {
        private readonly IGenericReposatory<Staff> Genstaff;
        private readonly IGenericReposatory<Department> GenDept;
        private readonly IStringLocalizer<StaffController> localizer;

        private readonly IMapper mapper;
        public StaffController(IGenericReposatory<Staff> Genstaff, IMapper mapper, IGenericReposatory<Department> GenDept, IStringLocalizer<StaffController> localizer)
        {
            this.Genstaff = Genstaff;
            this.mapper = mapper;
            this.localizer = localizer;
            this.GenDept = GenDept;
        }
        [HttpGet]
        [Authorize(Roles = "Admin", Policy = "Permission.Staffs.View")]
        public async Task<IActionResult> Getall()
        {
            var res = await Genstaff.GetAll();
            var data = mapper.Map<List<AllstaffDTO>>(res);
            return Ok(data);
        }
        [HttpGet("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Staffs.View")]
        public async Task<IActionResult> Getbyid(int id)
        {
            var res = await Genstaff.GetById(s => s.StaffId == id);
            if (res == null) return NotFound("Staff not found");
            var data = mapper.Map<AllstaffDTO>(res);
            return Ok(data);
        }
        [HttpGet("Search")]
        [Authorize(Roles = "Admin", Policy = "Permission.Staffs.View")]
        public async Task<IActionResult> Searchstaff([FromQuery] string Name)
        {
            string name=Name.ToLower().Trim();
            var res = await Genstaff.GetAllwithsearch(s => s.Name.Contains(name)|| s.Position.Contains(name),s=>s.Department);
            var data = mapper.Map<List<AllstaffDTO>>(res);
            return Ok(data);
        }
        [HttpPost]
        [Authorize(Roles = "Admin", Policy = "Permission.Staffs.Create")]
        public async Task<IActionResult> Createstaff(CreatestaffDTO createstaff, [FromQuery] int userId,
            [FromServices] UserManager<ApplicationUser> userManager)
        {
            if(!ModelState.IsValid)
                return BadRequest(ModelState);

            var user = await userManager.FindByIdAsync(userId.ToString());
            if (user == null || !await userManager.IsInRoleAsync(user, "Staff"))
                return BadRequest("A Staff account is required");
            if (await Genstaff.GetById(s => s.UserId == userId) != null)
                return Conflict("Staff profile already exists");
            var deptid = await GenDept.GetById(d => d.DepartmentId == createstaff.DepartmentId);
            if (deptid == null) return NotFound("Department not found");

            var staff = mapper.Map<Staff>(createstaff);
            staff.UserId = userId;

            await Genstaff.Create(staff);
            Genstaff.Save();

            var res = mapper.Map<AllstaffDTO>(staff);
            return Ok(res);
        }
        [HttpPut]
        [Authorize(Roles = "Staff")]
        public async Task<IActionResult> Updatestaff(UpdateStaffNameDTO updatestaff)
        {
            if(!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var staff = await Genstaff.GetById(s => s.UserId == userId);
            if (staff == null) return NotFound("Staff not found");

            staff.Name = updatestaff.Name.Trim();
            Genstaff.Save();
            return Ok(mapper.Map<AllstaffDTO>(staff));
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Staffs.Edit")]
        public async Task<IActionResult> UpdateEmployment(int id, CreatestaffDTO updatestaff)
        {
            var staff = await Genstaff.GetById(s => s.StaffId == id);
            if (staff == null) return NotFound("Staff not found");
            var userId = staff.UserId;
            var deptid = await GenDept.GetById(d => d.DepartmentId == updatestaff.DepartmentId);
            if (deptid == null) return NotFound("Department not found");

            mapper.Map(updatestaff, staff);
            staff.UserId = userId;

            Genstaff.update(staff);
            Genstaff.Save();

            var res = mapper.Map<AllstaffDTO>(staff);
            return Ok(res);
        }
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Staffs.Delete")]
        public async Task<IActionResult> Deletestaff(int id)
        {
            var staff = await Genstaff.GetById(s => s.StaffId == id);
            if (staff == null) return NotFound("Staff not found");

            Genstaff.delete(staff);
            Genstaff.Save();
            return Ok("Staff deleted successfully");
        }
    }
}
