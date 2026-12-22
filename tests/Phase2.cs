using System.Net.Http.Headers;
using System.Text.Json;
using Hospital.Core.Models;
using Hospital.EF.Data;
using Microsoft.EntityFrameworkCore;

static class Phase2
{
    public static async Task Run(ApplicationDbContext db, HttpClient client,
        Func<string, string, int, object?, string?, Task<JsonElement>> send, Action<bool, string> check,
        string manager, string employee, string creator, string clinician, string otherDoctor,
        string patient, string patient2, string patient3, int id, int appointmentId, int admissionId,
        Doctor doctor, Room room)
    {
        var departmentId = room.DepartmentId;
        var doctorId = doctor.DoctorId;
        var roomId = room.RoomId;
        var today = DateOnly.FromDateTime(DateTime.Now);
        var profile = new { name = "Patient", gender = "F", phone = "111", address = "home", age = 30 };
        var visit = new { doctorId, appointmentDate = today };
        object Admit(int appointment) => new { appointmentId = appointment, departmentId, roomId };
        object EditRoom(int capacity, bool isAvailable) => new { room.RoomNumber, capacity, departmentId, isAvailable };

        await send("POST", "Patient", 409, profile, patient);
        await send("POST", "Doctor", 409, new { name = "D", specialty = "S", gender = "M", departmentId }, clinician);
        await send("POST", "Accountant", 409, new { name = "Accountant", gender = "F" }, creator);
        await send("GET", "Patient/Me", 200, null, patient);
        await send("GET", "Accountant/Me", 200, null, creator);
        await send("GET", "Staff/Me", 200, null, employee);
        await send("GET", "Doctor/Me", 200, null, clinician);
        await send("GET", "Staff/Me", 403, null, patient);
        await send("GET", "Patient/Me", 404, null, patient2);
        var id2 = (await send("POST", "Patient", 200, profile, patient2)).GetProperty("patientId").GetInt32();
        await send("POST", "Patient", 200, profile, patient3);
        await send("DELETE", "Patient", 409, null, patient);
        await send("DELETE", "Doctor", 409, null, clinician);
        await send("DELETE", $"Department/{departmentId}", 409, null, manager);
        await send("POST", "Department", 409, new { name = " test " }, manager);
        await send("POST", "Room", 409, EditRoom(2, true), manager);
        await send("DELETE", $"Room/{roomId}", 409, null, manager);

        foreach (decimal amount in new[] { 0m, -1m, 0.001m, 10000000000000000m })
            await send("POST", "Billing", 400, new { patientId = id, amount }, creator);
        var bill = await send("POST", "Billing", 200, new { patientId = id, amount = 12.75m }, creator);
        check(bill.GetProperty("amount").GetDecimal() == 12.75m, "fractional bill");
        var billPath = "Billing/" + bill.GetProperty("billingId").GetInt32();
        await send("PUT", billPath, 409, new { patientId = id2, amount = 20 }, creator);
        await send("PUT", billPath, 400, new { patientId = id, amount = -1 }, creator);
        await send("PUT", billPath, 200, new { patientId = id, amount = 20.05m }, creator);
        var saved = await send("GET", billPath, 200, null, creator);
        check(saved.GetProperty("billingDate").GetDateTime() == bill.GetProperty("billingDate").GetDateTime(),
            "amount-only change preserves billing date");
        check(saved.GetProperty("amount").GetDecimal() == 20.05m && saved.GetProperty("patientId").GetInt32() == id,
            "amount and patient persisted");

        await send("POST", "Appointment", 409, visit, patient);
        await send("PATCH", $"Appointment/{appointmentId}/Complete", 409, null, clinician);
        await send("PUT", $"Appointment/{appointmentId}", 409, visit, patient);
        await send("POST", "Inpatient_Admission", 409, Admit(appointmentId), clinician);
        var future = await send("POST", "Appointment", 200, new { doctorId, appointmentDate = today.AddDays(1) }, patient);
        var futureId = future.GetProperty("appointmentId").GetInt32();
        await send("PUT", $"Appointment/{futureId}", 409, visit, patient);
        await send("PATCH", $"Appointment/{futureId}/Complete", 400, null, clinician);
        await send("POST", "Inpatient_Admission", 400, Admit(futureId), clinician);
        var another = new Appointment { PatientId = id, DoctorId = doctorId, AppointmentDate = today.AddDays(-1) };
        db.Appointments.Add(another);
        await db.SaveChangesAsync();
        await send("POST", "Inpatient_Admission", 409, Admit(another.AppointmentId), clinician);
        var a = (await send("POST", "Appointment", 200, visit, patient2)).GetProperty("appointmentId").GetInt32();
        var b = (await send("POST", "Appointment", 200, visit, patient3)).GetProperty("appointmentId").GetInt32();
        await send("POST", "Appointment", 409, visit, patient2);
        await send("POST", "Inpatient_Admission", 403, Admit(a), otherDoctor);
        var department = new Department { Name = "Other" };
        var different = new Room { RoomNumber = 2, Capacity = 1, IsAvailable = true, Department = department };
        db.Rooms.Add(different);
        await db.SaveChangesAsync();
        await send("PUT", "Doctor", 409, new { name = "D", specialty = "S", gender = "M", departmentId = different.DepartmentId }, clinician);
        await send("PUT", $"Room/{roomId}", 409, new { room.RoomNumber, capacity = 2, isAvailable = true,
            departmentId = different.DepartmentId }, manager);
        await send("POST", "Inpatient_Admission", 400, new { appointmentId = a, departmentId, roomId = different.RoomId }, clinician);
        await send("POST", "Inpatient_Admission", 400, new { appointmentId = a, departmentId = department.DepartmentId, roomId = different.RoomId }, clinician);
        await send("PUT", $"Room/{roomId}", 200, EditRoom(2, false), manager);
        await send("POST", "Inpatient_Admission", 409, Admit(a), clinician);
        var reopened = await send("PUT", $"Room/{roomId}", 200, EditRoom(2, true), manager);
        check(reopened.GetProperty("availableBeds").GetInt32() == 1 && reopened.GetProperty("canAdmit").GetBoolean(), "one free bed");

        async Task<int> Compete(int appointment)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/Inpatient_Admission");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", clinician);
            request.Content = JsonContent.Create(Admit(appointment));
            using var response = await client.SendAsync(request);
            return (int)response.StatusCode;
        }
        var statuses = await Task.WhenAll(Compete(a), Compete(b));
        check(statuses.Order().SequenceEqual(new[] { 200, 409 }), "last bed: " + string.Join(",", statuses));
        var rejected = statuses[0] == 409 ? a : b;
        var loser = rejected == a ? patient2 : patient3;
        check(await db.Inpatient_Admissions.CountAsync(i => i.RoomId == roomId && i.DischargeDate == null) == 2, "capacity");
        check(await db.Appointments.AsNoTracking().AnyAsync(x => x.AppointmentId == rejected && x.Status == "Pending"), "rejected stays pending");
        var available = await send("GET", "Room/AllRoomAvilable", 200, null, manager);
        check(!available.EnumerateArray().Any(r => r.GetProperty("roomId").GetInt32() == roomId), "full room excluded");
        await send("PUT", $"Room/{roomId}", 409, EditRoom(1, true), manager);
        await send("PUT", $"Room/{roomId}", 200, EditRoom(2, false), manager);
        await send("PUT", $"Inpatient_Admission/discharged/{admissionId}", 200, null, clinician);
        await send("PUT", $"Inpatient_Admission/discharged/{admissionId}", 409, null, clinician);
        var closed = await send("GET", $"Room/{roomId}", 200, null, manager);
        check(!closed.GetProperty("canAdmit").GetBoolean() && closed.GetProperty("occupiedBeds").GetInt32() == 1, "closed stays closed");
        check(await db.Appointments.AsNoTracking().AnyAsync(x => x.AppointmentId == appointmentId && x.Status == "Completed"), "discharge completes appointment");
        await send("PATCH", $"Appointment/{rejected}/Complete", 404, null, otherDoctor);
        await send("PATCH", $"Appointment/{rejected}/Complete", 403, null, loser);
        await send("PATCH", $"Appointment/{rejected}/Complete", 200, null, clinician);
        await send("PATCH", $"Appointment/{rejected}/Complete", 409, null, clinician);
        await send("PUT", $"Appointment/{rejected}", 409, visit, loser);
        await send("POST", "Appointment", 200, visit, loser);
    }
}
