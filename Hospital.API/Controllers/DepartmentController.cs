using Hospital.API.Filtter;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using AutoMapper;
using Hospital.Core.DTO.Department;
using Hospital.Core.DTO.Patient;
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
    public class DepartmentController : ControllerBase
    {
        private readonly IGenericReposatory<Department> GenDept;
        private readonly IMapper mapper;
        private readonly IStringLocalizer<DepartmentController> localizer;
        public DepartmentController(IGenericReposatory<Department> GenDept, IMapper mapper, IStringLocalizer<DepartmentController> localizer)
        {
            this.GenDept = GenDept;
            this.mapper = mapper;
            this.localizer = localizer;
        }
        [HttpGet]
        public async Task<IActionResult> Getall()
        {
            var res = await GenDept.GetAll();
            var data = mapper.Map<List<AllDepartmentDTO>>(res);
            return Ok(data);
        }
        [HttpGet("{id}")]
        public async Task<IActionResult> Getbyid(int id)
        {
            var res = await GenDept.GetById(s => s.DepartmentId == id);
            if (res == null) return NotFound("Department not found");
            var data = mapper.Map<AllDepartmentDTO>(res);
            return Ok(data);
        }
        [HttpPost]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Admin", Policy = "Permission.Departments.Create")]
        public async Task<IActionResult> CreateDepartment(CreateDepartmentDTO createDepartment)
        {
            if(!ModelState.IsValid)
                return BadRequest(ModelState);

            createDepartment.Name = createDepartment.Name.Trim();
            if (await GenDept.GetQueryable().AnyAsync(d => d.Name.ToUpper() == createDepartment.Name.ToUpper()))
                return Conflict("Department name already exists");
            var department = mapper.Map<Department>(createDepartment);
            await GenDept.Create(department);
            await GenDept.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllDepartmentDTO>(department);
            return Ok(res);
        }
        [HttpPut("{id}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Admin", Policy = "Permission.Departments.Edit")]
        public async Task<IActionResult> UpdateDepartment(int id,CreateDepartmentDTO createDepartment)
        {
            if(!ModelState.IsValid)
                return BadRequest(ModelState);

            var department = await GenDept.GetById(p => p.DepartmentId ==id);
            if(department==null) return NotFound("Department not found");

            createDepartment.Name = createDepartment.Name.Trim();
            if (await GenDept.GetQueryable().AnyAsync(d => d.DepartmentId != id &&
                d.Name.ToUpper() == createDepartment.Name.ToUpper()))
                return Conflict("Department name already exists");
            mapper.Map(createDepartment, department);
            await GenDept.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllDepartmentDTO>(department);
            return Ok(res);
        }
        [HttpDelete("{id}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Admin", Policy = "Permission.Departments.Delete")]
        public async Task<IActionResult> DeleteDepartment(int id)
        {
            var department = await GenDept.GetById(p => p.DepartmentId==id);
            if (department == null) return NotFound("Department not found");

            if (await GenDept.GetQueryable().AnyAsync(d => d.DepartmentId == id &&
                (d.Rooms.Any() || d.Doctors.Any() || d.Staff.Any() || d.Inpatient_Admissions.Any())))
                return Conflict("Department has linked records");
            GenDept.delete(department);
            await GenDept.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllDepartmentDTO>(department);
            return Ok(res);
        }
    }
}
