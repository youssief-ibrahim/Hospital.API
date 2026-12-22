using Hospital.API.Filtter;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Threading.Tasks;
using AutoMapper;
using Hospital.Core.DTO.Inpatient_Admission;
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
    public class Inpatient_AdmissionController : ControllerBase
    {
        private readonly IGenericReposatory<Inpatient_Admission> GenInpatient;
        private readonly IGenericReposatory<Department> GenDep;
        private readonly IGenericReposatory<Patient> GenPatint;
        private readonly IGenericReposatory<Doctor> GenDoctor;
        private readonly IGenericReposatory<Room> GenRoom;
        private readonly IGenericReposatory<Appointment> GenAppoint;
        private readonly IStringLocalizer<Inpatient_AdmissionController> localizer;

        private readonly IMapper mapper;
        public Inpatient_AdmissionController(IGenericReposatory<Inpatient_Admission> GenInpatient, IGenericReposatory<Department> GenDep, IGenericReposatory<Patient> GenPatint, IGenericReposatory<Doctor> GenDoctor, IGenericReposatory<Room> GenRoom, IGenericReposatory<Appointment> GenAppoint, IMapper mapper, IStringLocalizer<Inpatient_AdmissionController> localizer)
        {
            this.GenInpatient = GenInpatient;
            this.GenDep = GenDep;
            this.GenPatint = GenPatint;
            this.GenDoctor = GenDoctor;
            this.GenRoom = GenRoom;
            this.GenAppoint = GenAppoint;
            this.mapper = mapper;
            this.localizer = localizer;
        }
        [HttpGet]
        [Authorize(Roles = "Admin", Policy = "Permission.InpatientAdmissions.View")]
        public async Task<IActionResult> Getall()
        {
            var res = await GenInpatient.GetAll();
            var data = mapper.Map<List<AllInpatient_AdmissionDTO>>(res);
            return Ok(data);
        }
        [HttpGet("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.InpatientAdmissions.View")]
        public async Task<IActionResult> GetByid(int id)
        {
            var res = await GenInpatient.GetById(s => s.Inpatient_AdmissionId == id);
            if (res == null) return NotFound("Inpatient_Admission not found");
            var data = mapper.Map<AllInpatient_AdmissionDTO>(res);
            return Ok(data);
        }
        [HttpGet("DoctorAdmissions")]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> GetAdmissionsForDoctor()
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userid)) return Unauthorized();
            var doctor = await GenDoctor.GetById(d => d.UserId == userid);
            if (doctor == null) return NotFound("Doctor not found");

            var res = await GenInpatient.FindAll(i => i.DoctorId == doctor.DoctorId);
            if (res.Count == 0) return NotFound("No admissions found for this doctor");

            var data = mapper.Map<List<AllInpatient_AdmissionDTO>>(res);
            return Ok(data);
        }
        [HttpGet("PatientAdmissions/{PatientId}")]
        [Authorize(Roles = "Admin,Doctor,Patient")]
        public async Task<IActionResult> GetAdmissionsForPatient(int PatientId)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Unauthorized();
            bool admin = User.IsInRole("Admin");
            bool doctor = User.IsInRole("Doctor");
            bool self = User.IsInRole("Patient") &&
                await GenPatint.GetById(p => p.PatientId == PatientId && p.UserId == userId) != null;
            if (!admin && !doctor && !self) return Forbid();
            var res = await GenInpatient.FindAll(i => i.PatientId == PatientId &&
                (admin || self || (doctor && i.Doctor.UserId == userId)));
            if(res.Count == 0) return NotFound("No admissions found for this patient");
            var data = mapper.Map<List<AllInpatient_AdmissionDTO>>(res);
            return Ok(data);
        }

        [HttpPost]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> CreateInPatientAdmission(CreateInpatient_AdmissionDTO createInpatient)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var doctor = await GenDoctor.GetById(d => d.UserId == userId);
            if (doctor == null) return NotFound("Doctor not found");

            var appointment = await GenAppoint.checkId(createInpatient.AppointmentId);
            if (appointment == null) return NotFound("Appointment not found");
            if (appointment.DoctorId != doctor.DoctorId) return Forbid();
            if (appointment.Status != "Pending") return Conflict("Only pending appointments can be admitted");
            if (appointment.AppointmentDate > DateOnly.FromDateTime(DateTime.Now))
                return BadRequest("Cannot admit a future appointment");

            if (await GenInpatient.GetQueryable().AnyAsync(i => i.DischargeDate == null &&
                (i.PatientId == appointment.PatientId || i.AppointmentId == appointment.AppointmentId)))
                return Conflict("This patient or appointment already has an active admission");

            var room = await GenRoom.checkId(createInpatient.RoomId);
            if (room == null) return NotFound("Room not found");
            if (await GenDep.checkId(createInpatient.DepartmentId) == null) return NotFound("Department not found");
            if (room.DepartmentId != createInpatient.DepartmentId || doctor.DepartmentId != room.DepartmentId)
                return BadRequest("The doctor and room must belong to the selected department");
            if (!room.IsAvailable) return Conflict("Room is closed");
            var occupied = await GenInpatient.GetQueryable().CountAsync(i =>
                i.RoomId == room.RoomId && i.DischargeDate == null);
            if (occupied >= room.Capacity) return Conflict("Room is full");

            var inpatient = mapper.Map<Inpatient_Admission>(createInpatient);
            inpatient.DoctorId = doctor.DoctorId;
            inpatient.PatientId = appointment.PatientId;
            inpatient.AdmissionDate = DateTime.Now;
            inpatient.DischargeDate = null;
            appointment.Status = "Admitted";
            await GenInpatient.Create(inpatient);
            await GenInpatient.SaveAsync(HttpContext.RequestAborted);
            return Ok(mapper.Map<AllInpatient_AdmissionDTO>(inpatient));
        }

        [HttpPut("discharged/{Inpatient_AdmissionId}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Doctor")]
        public Task<IActionResult> DischargeInPatientAdmission(int Inpatient_AdmissionId)
        {
            return CloseAdmission(Inpatient_AdmissionId, cancel: false);
        }

        [HttpPut("cancel/{Inpatient_AdmissionId}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Doctor")]
        public Task<IActionResult> CancelInPatientAdmission(int Inpatient_AdmissionId)
        {
            return CloseAdmission(Inpatient_AdmissionId, cancel: true);
        }

        private async Task<IActionResult> CloseAdmission(int id, bool cancel)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var doctor = await GenDoctor.GetById(d => d.UserId == userId);
            if (doctor == null) return NotFound("Doctor not found");
            var inpatient = await GenInpatient.GetById(i => i.Inpatient_AdmissionId == id, i => i.Appointment);
            if (inpatient == null) return NotFound("Inpatient_Admission not found");
            if (inpatient.DoctorId != doctor.DoctorId) return Forbid();
            if (inpatient.DischargeDate != null) return Conflict("Admission already closed");

            var appointment = inpatient.Appointment;
            if (appointment.Status != "Admitted" || appointment.PatientId != inpatient.PatientId ||
                appointment.DoctorId != inpatient.DoctorId)
                return Conflict("Appointment does not match this admission");

            if (cancel)
            {
                // Retain the existing cancellation contract until a separate status is available.
                GenInpatient.delete(inpatient);
                appointment.Status = "Pending";
            }
            else
            {
                var now = DateTime.Now;
                if (now < inpatient.AdmissionDate) return Conflict("Discharge cannot precede admission");
                inpatient.DischargeDate = now;
                appointment.Status = "Completed";
            }
            await GenInpatient.SaveAsync(HttpContext.RequestAborted);
            if (cancel) return Ok("Inpatient admission cancelled successfully");
            return Ok(mapper.Map<AllInpatient_AdmissionDTO>(inpatient));
        }
    }
}
