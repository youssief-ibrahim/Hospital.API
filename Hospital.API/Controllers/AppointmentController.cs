using Hospital.API.Filtter;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using AutoMapper;
using Hospital.Core.DTO.Appointment;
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
    public class AppointmentController : ControllerBase
    {
        private readonly IGenericReposatory<Appointment> GenAppoint;
        private readonly IGenericReposatory<Patient> GenPatint;
        private readonly IGenericReposatory<Doctor> GenDoctor;
        private readonly IMapper mapper;
        private readonly IStringLocalizer<AppointmentController> localizer;
        public AppointmentController(IGenericReposatory<Appointment> GenAppoint, IGenericReposatory<Patient> GenPatint, IGenericReposatory<Doctor> GenDoctor, IMapper mapper, IStringLocalizer<AppointmentController> localizer)
        {
            this.GenAppoint = GenAppoint;
            this.GenPatint = GenPatint;
            this.GenDoctor = GenDoctor;
            this.mapper = mapper;
            this.localizer = localizer;
        }
        [HttpGet]
        [Authorize(Roles = "Admin", Policy = "Permission.Appointments.View")]
        public async Task<IActionResult> Getall()
        {
            var res = await GenAppoint.GetAll();
            var data = mapper.Map<List<AllAppointmentDTO>>(res);
            return Ok(data);
        }
        [HttpGet("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Appointments.View")]
        public async Task<IActionResult> GetByid(int id)
        {
            var res = await GenAppoint.GetById(s=>s.AppointmentId==id);
            if (res == null) return NotFound("Appointment not found");
            var data = mapper.Map<AllAppointmentDTO>(res);
            return Ok(data);
        }
        [HttpGet("PatientId")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> getpatintid()
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userid)) return Unauthorized();
            var patient = await GenPatint.GetById(p => p.UserId == userid);
            if(patient == null) return NotFound("Patient not found");

            var res = await GenAppoint.FindAll(s => s.PatientId == patient.PatientId);

            var data = mapper.Map<List<AllAppointmentDTO>>(res);
            return Ok(data);
        }
        [HttpPost]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Patient")]
        public Task<IActionResult> CreateAppointment(CreateAppointmentDTO createAppointment)
        {
            return SaveAppointment(null, createAppointment);
        }

        [HttpPut("{appointmentId}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Patient")]
        public Task<IActionResult> UpdateAppointment(int appointmentId, CreateAppointmentDTO updateAppointment)
        {
            return SaveAppointment(appointmentId, updateAppointment);
        }

        private async Task<IActionResult> SaveAppointment(int? appointmentId, CreateAppointmentDTO request)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var patient = await GenPatint.GetById(p => p.UserId == userId);
            if (patient == null) return NotFound("Patient not found");

            Appointment appointment;
            if (appointmentId.HasValue)
            {
                var existing = await GenAppoint.GetById(a =>
                    a.AppointmentId == appointmentId.Value && a.PatientId == patient.PatientId);
                if (existing == null) return NotFound("Appointment not found");
                if (!await CanChange(existing)) return Conflict("Only pending appointments can be changed");
                appointment = existing;
            }
            else
            {
                appointment = new Appointment { PatientId = patient.PatientId };
            }

            if (request.AppointmentDate < DateOnly.FromDateTime(DateTime.Now))
                return BadRequest("Appointment date cannot be in the past");
            var doctor = await GenDoctor.checkId(request.DoctorId);
            if (doctor == null) return NotFound("Doctor not found");
            if (!doctor.IsAvailable) return BadRequest("Doctor is not available");

            var duplicate = await GenAppoint.GetQueryable().AnyAsync(a =>
                a.AppointmentId != appointment.AppointmentId && a.PatientId == patient.PatientId &&
                a.DoctorId == request.DoctorId && a.AppointmentDate == request.AppointmentDate &&
                (a.Status == "Pending" || a.Status == "Admitted"));
            if (duplicate) return Conflict("An active appointment already exists for this patient, doctor and day");

            mapper.Map(request, appointment);
            if (!appointmentId.HasValue) await GenAppoint.Create(appointment);
            await GenAppoint.SaveAsync(HttpContext.RequestAborted);
            return Ok(mapper.Map<AllAppointmentDTO>(appointment));
        }

        private async Task<bool> CanChange(Appointment appointment)
        {
            return appointment.Status == "Pending" && !await GenAppoint.GetQueryable().AnyAsync(a =>
                a.AppointmentId == appointment.AppointmentId &&
                a.Inpatient_Admissions!.Any(i => i.DischargeDate == null));
        }

        [HttpPatch("{appointmentId}/Complete")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> CompleteAppointment(int appointmentId)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var appointment = await GenAppoint.GetById(a =>
                a.AppointmentId == appointmentId && a.Doctor.UserId == userId);
            if (appointment == null) return NotFound("Appointment not found");
            if (!await CanChange(appointment)) return Conflict("Only pending appointments can be completed");
            if (appointment.AppointmentDate > DateOnly.FromDateTime(DateTime.Now))
                return BadRequest("Cannot complete a future appointment");

            appointment.Status = "Completed";
            await GenAppoint.SaveAsync(HttpContext.RequestAborted);
            return Ok(mapper.Map<AllAppointmentDTO>(appointment));
        }

        [HttpDelete("{appointmentId}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> DeleteAppointment(int appointmentId)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userid)) return Unauthorized();
            var patient = await GenPatint.GetById(p => p.UserId == userid);
            if (patient == null) return NotFound("Patient not found");

            var appointment = await GenAppoint.GetById(a =>
                a.AppointmentId == appointmentId && a.PatientId == patient.PatientId);
            if (appointment == null) return NotFound("Appointment not found");
            if (!await CanChange(appointment))
                return Conflict("Only pending appointments can be changed");

            GenAppoint.delete(appointment);
            await GenAppoint.SaveAsync(HttpContext.RequestAborted);

            return Ok(mapper.Map<AllAppointmentDTO>(appointment));
        }
    }
}
