using Hospital.API.Filtter;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using AutoMapper;
using Hospital.Core.DTO.Department;
using Hospital.Core.DTO.Doctor;
using Hospital.Core.IReposatory;
using Hospital.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Hospital.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class DoctorController : ControllerBase
    {
        private readonly IGenericReposatory<Doctor> GenDoctor;
        private readonly IGenericReposatory<Department> GenDept;
        private readonly IMapper mapper;
        private readonly IStringLocalizer<DoctorController> localizer;
        public DoctorController(IGenericReposatory<Doctor> GenDoctor, IMapper mapper, IGenericReposatory<Department> GenDept, IStringLocalizer<DoctorController> localizer)
        {
            this.GenDoctor = GenDoctor;
            this.mapper = mapper;
            this.GenDept = GenDept;
            this.localizer = localizer;
        }
        [HttpGet]
        [Authorize(Roles = "Admin", Policy = "Permission.Doctors.View")]
        public async Task<IActionResult> Getall()
        {
            var res = await GenDoctor.GetAll();
            var data = mapper.Map<List<AllDoctorDTO>>(res);
            return Ok(data);
        }
        [HttpGet("Departmet/{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Doctors.View")]
        public async Task<IActionResult> GetallwithDepartment(int id)
        {
            var res = await GenDoctor.FindAll(s => s.DepartmentId == id,s=>s.Department);
            var data = mapper.Map<List<DoctorDepartmentDTO>>(res);
            return Ok(data);
        }
        [HttpGet("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Doctors.View")]
        public async Task<IActionResult> Getbyid(int id)
        {
            var res = await GenDoctor.GetById(s => s.DoctorId == id);
            if (res == null) return NotFound("Doctor not found");
            var data = mapper.Map<AllDoctorDTO>(res);
            return Ok(data);
        }
        [HttpGet("Me")]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> GetMyProfile()
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var profile = await GenDoctor.GetById(p => p.UserId == userId);
            if (profile == null) return NotFound("Doctor not found");
            return Ok(mapper.Map<AllDoctorDTO>(profile));
        }

        [HttpPost]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> Createdoctor(CreateDoctorDTO createDoctor)
        {
            if(!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var deptid = await GenDept.GetById(d => d.DepartmentId == createDoctor.DepartmentId);
            if (deptid == null) return NotFound("Department not found");

            if (await GenDoctor.GetQueryable().AnyAsync(p => p.UserId == userId))
                return Conflict("Doctor profile already exists");
            var doctor = mapper.Map<Doctor>(createDoctor);
            doctor.UserId = userId;

            await GenDoctor.Create(doctor);
            await GenDoctor.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllDoctorDTO>(doctor);
            return Ok(res);
        }
        [HttpPut]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> UpdateDoctor(CreateDoctorDTO createDoctor)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var doctor = await GenDoctor.GetById(p => p.UserId == userId);
            if (doctor == null) return NotFound("Doctor not found");

            var deptid = await GenDept.GetById(d => d.DepartmentId == createDoctor.DepartmentId);
            if (deptid == null) return NotFound("Department not found");

            if (doctor.DepartmentId != createDoctor.DepartmentId &&
                await GenDoctor.GetQueryable().AnyAsync(d => d.UserId == userId &&
                    d.Inpatient_Admissions.Any(i => i.DischargeDate == null)))
                return Conflict("Cannot change department during active admissions");
            mapper.Map(createDoctor, doctor);
            await GenDoctor.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllDoctorDTO>(doctor);
            return Ok(res);
        }
        [HttpDelete]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> DeleteDoctor()
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var doctor = await GenDoctor.GetById(p => p.UserId == userId);
            if (doctor == null) return NotFound("Doctor not found");

            if (await GenDoctor.GetQueryable().AnyAsync(p => p.UserId == userId &&
                (p.Appointments.Any() || p.Laboratories.Any() || p.Inpatient_Admissions.Any())))
                return Conflict("Doctor has linked records");
            GenDoctor.delete(doctor);
            await GenDoctor.SaveAsync(HttpContext.RequestAborted);

            return Ok("Doctor deleted successfully");
        }
    }
}
