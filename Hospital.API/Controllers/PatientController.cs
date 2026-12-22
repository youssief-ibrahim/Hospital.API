using Hospital.API.Filtter;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Threading.Tasks;
using AutoMapper;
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
    public class PatientController : ControllerBase
    {
        private readonly IGenericReposatory<Patient> GenPatint;
        private readonly IMapper mapper;
        private readonly IStringLocalizer<PatientController> localizer;
        public PatientController(IGenericReposatory<Patient> GenPatint, IMapper mapper, IStringLocalizer<PatientController> localizer)
        {
            this.GenPatint = GenPatint;
            this.localizer = localizer;
            this.mapper = mapper;
        }
        [HttpGet]
        [Authorize(Roles = "Admin,Doctor")]
        public async Task<IActionResult> Getall()
        {
            var res = await GenPatint.GetAll();
            var data = mapper.Map<List<AllPatientDTO>>(res);
            return Ok(data);
        }
        [HttpGet("{id}")]
        [Authorize(Roles = "Admin,Doctor")]
        public async Task<IActionResult> Getbyid(int id)
        {
            var res = await GenPatint.GetById(s => s.PatientId == id);
            if (res == null) return NotFound("Patient not found");
            var data = mapper.Map<AllPatientDTO>(res);
            return Ok(data);
        }
        [HttpGet("Me")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> GetMyProfile()
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var profile = await GenPatint.GetById(p => p.UserId == userId);
            if (profile == null) return NotFound("Patient not found");
            return Ok(mapper.Map<AllPatientDTO>(profile));
        }

        [HttpPost]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> Createpatent(CreatePatientDTO createPatient)
        {
            if(!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userid)) return Unauthorized();

            if (await GenPatint.GetQueryable().AnyAsync(p => p.UserId == userid))
                return Conflict("Patient profile already exists");
            var patient = mapper.Map<Patient>(createPatient);
            patient.UserId = userid;

            await GenPatint.Create(patient);
            await GenPatint.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllPatientDTO>(patient);
            return Ok(res);
        }
        [HttpPut]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> UpdatePaient(CreatePatientDTO createPatient)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userid)) return Unauthorized();
            var patient = await GenPatint.GetById(p => p.UserId == userid);

            if (patient == null) return NotFound("Patient not found");
            mapper.Map(createPatient, patient);
            await GenPatint.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllPatientDTO>(patient);
            return Ok(res);
        }
        [HttpDelete]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> DeletePaient()
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userid)) return Unauthorized();
            var patient = await GenPatint.GetById(p => p.UserId == userid);
            if (patient == null) return NotFound("Patient not found");

            if (await GenPatint.GetQueryable().AnyAsync(p => p.UserId == userid &&
                (p.Appointments.Any() || p.Laboratories.Any() || p.Inpatient_Admissions.Any() || p.Billings.Any())))
                return Conflict("Patient has linked records");
            GenPatint.delete(patient);
            await GenPatint.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllPatientDTO>(patient);
            return Ok(res);
        }

    }
}
