using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Hospital.Core.IReposatory;
using Hospital.Core.Models;
using Hospital.EF.Data;
using Hospital.EF.Seeds;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Api = Hospital.API.Program;

// One in-memory database, separate connections for competing HTTP requests.
await using var connection = new SqliteConnection($"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False");
await connection.OpenAsync();
var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.Configuration.Sources.Clear();
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["JWT:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
    ["JWT:ValidIssuerIP"] = "test",
    ["JWT:ValidAudienceIP"] = "test"
});
builder.WebHost.UseUrls("http://127.0.0.1:0");
Api.ConfigureServices(builder);
builder.Services.AddControllers().AddApplicationPart(typeof(Api).Assembly);
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.RemoveAll<ApplicationDbContext>();
builder.Services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
// SQLite cannot generate the integer part of the owned composite key like SQL Server.
int nextToken = 0;
int simulateConflict = 0;
builder.Services.AddScoped(_ =>
{
    var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection.ConnectionString).Options;
    var database = new ApplicationDbContext(options);
    database.SavingChanges += (_, _) =>
    {
        foreach (var entry in database.ChangeTracker.Entries<RefreshToken>().Where(e => e.State == EntityState.Added))
        {
            entry.Property<int>("Id").CurrentValue = Interlocked.Increment(ref nextToken);
            entry.Property<int>("Id").IsTemporary = false;
        }
    };
    database.SavedChanges += (_, _) =>
    {
        if (Interlocked.Exchange(ref simulateConflict, 0) == 1)
            throw new DbUpdateConcurrencyException("Test conflict after SQL writes, before transaction commit");
    };
    return database;
});
var mail = new TestMail();
builder.Services.AddSingleton<IEmailService>(mail);
await using var app = builder.Build();
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Exception ex) { Console.Error.WriteLine(ex.GetBaseException().GetType().Name + " " + ex.GetBaseException().Message); throw; }
});
Api.ConfigurePipeline(app);
using var scope = app.Services.CreateScope();
var services = scope.ServiceProvider;
var db = services.GetRequiredService<ApplicationDbContext>();
await db.Database.EnsureCreatedAsync();
await DefaultRoles.SeedAsync(services.GetRequiredService<RoleManager<ApplicationRole>>());
await DefultUser.SeedAdminAllPermissions(services.GetRequiredService<RoleManager<ApplicationRole>>());
var users = services.GetRequiredService<UserManager<ApplicationUser>>();
var password = Guid.NewGuid().ToString("N") + "aZ1!";
async Task<ApplicationUser> Account(string name, string role)
{
    var user = new ApplicationUser { UserName = name, Email = name + "@example.org", EmailConfirmed = true };
    if (!(await users.CreateAsync(user, password)).Succeeded || !(await users.AddToRoleAsync(user, role)).Succeeded)
        throw new Exception("Account fixture failed");
    return user;
}
var admin = await Account("manager", "Admin");
var staff = await Account("employee", "Staff");
var first = await Account("first", "Accountant");
var other = await Account("other", "Accountant");
var clinician = await Account("clinician", "Doctor");
var second = await Account("second", "Doctor");
var dept = new Department { Name = "Test" };
var doctor = new Doctor { User = clinician, Name = "A", Gender = "F", Specialty = "Test", IsAvailable = true, Department = dept };
var room = new Room { Department = dept, Capacity = 2, RoomNumber = 1, IsAvailable = true };
var owner = new Accountant { User = first, Name = "A", Gender = "F" };
db.AddRange(doctor, room, owner, new Accountant { User = other, Name = "B", Gender = "M" },
    new Doctor { User = second, Name = "B", Gender = "M", Specialty = "Test", Department = dept });
await db.SaveChangesAsync();
await app.StartAsync();
using var client = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = new Uri(app.Urls.Single()) };
var count = 0;
void Check(bool ok, string label)
{
    if (!ok) throw new Exception("Failed: " + label);
    count++;
}
async Task<JsonElement> Send(string method, string path, int expected, object? body = null, string? jwt = null)
{
    using var request = new HttpRequestMessage(new HttpMethod(method), "/api/" + path);
    if (jwt != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
    if (body != null) request.Content = JsonContent.Create(body);
    using var response = await client.SendAsync(request);
    Check((int)response.StatusCode == expected, method + " " + path.Split('?')[0] + " got " + (int)response.StatusCode);
    if (response.Content.Headers.ContentType?.MediaType == "application/json")
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    return default;
}
async Task<string> Login(string userName) =>
    (await Send("POST", "Authentication/login", 200, new { userName, password })).GetProperty("token").GetString()!;

await Send("GET", "Inpatient_Admission/PatientAdmissions/1", 401);
var email = "patient@example.org";
await Send("POST", "Account/Regiser", 200, new { name = "Test", userName = "patient", email, password });
var code = mail.Code;
var registered = (await users.FindByEmailAsync(email))!;
Check((await users.GetRolesAsync(registered)).SequenceEqual(new[] { "Patient" }), "registration roles");
await Send("POST", "Account/ResetPassword", 400, new { email, code, newPassword = password });
await Send("GET", $"Account/ConfirmEmail?email={email}&code={code}", 200);
await Send("GET", $"Account/ConfirmEmail?email={email}&code={code}", 400);
var session = await Send("POST", "Authentication/login", 200, new { userName = "patient", password });
var original = session.GetProperty("refreshToken").GetString()!;
Check(!await db.Users.AnyAsync(u => u.RefreshTokens.Any(t => t.Token == original)), "token is hashed");
var rotated = await Send("POST", "Authentication/refresh-token", 200, new { token = original });
var current = rotated.GetProperty("refreshToken").GetString()!;
Check(current != original, "token rotated");
await Send("POST", "Authentication/refresh-token", 400, new { token = original });
await Send("POST", "Authentication/refresh-token", 400, new { token = RefreshToken.Digest(current) });
await Send("POST", "Authentication/refresh-token?refreshToken=" + Uri.EscapeDataString(current), 200);
var patient = rotated.GetProperty("token").GetString()!;
await Send("DELETE", "Accountant/1", 403, jwt: patient);
await Send("PUT", "Patient", 404, new { name = "T", age = 25, gender = "M", phone = "123", address = "home" }, patient);
var profile = await Send("POST", "Patient", 200, new { name = "T", age = 25, gender = "M", phone = "123", address = "home" }, patient);
var id = profile.GetProperty("patientId").GetInt32();
Check(id != registered.Id, "fixture has distinct ids");
await Send("GET", "Billing/patient/999", 403, jwt: patient);
await Send("GET", "Inpatient_Admission/PatientAdmissions/999", 403, jwt: patient);
var appt = await Send("POST", "Appointment", 200, new { doctorId = doctor.DoctorId, status = "Completed" }, patient);
Check(appt.GetProperty("status").GetString() == "Pending", "server controls status");
Check((await Send("GET", "Appointment/PatientId", 200, jwt: patient)).GetArrayLength() == 1, "own appointment");
var appointmentId = appt.GetProperty("appointmentId").GetInt32();
var clinicianJwt = await Login("clinician");
var admission = await Send("POST", "Inpatient_Admission", 200, new { appointmentId, departmentId = dept.DepartmentId, roomId = room.RoomId }, clinicianJwt);
var admissionId = admission.GetProperty("inpatient_AdmissionId").GetInt32();
var otherDoctor = await Login("second");
await Send("PUT", "Inpatient_Admission/discharged/" + admissionId, 403, jwt: otherDoctor);
await Send("DELETE", "Appointment/" + appointmentId, 409, jwt: patient);
await Send("GET", "Inpatient_Admission/PatientAdmissions/" + id, 200, jwt: patient);
var manager = await Login("manager");
var adminRole = await db.Roles.SingleAsync(r => r.Name == "Admin");
await Send("DELETE", "Role/" + adminRole.Id, 400, jwt: manager);
await Send("POST", "Role/ManageRoles/" + admin.Id, 409, new { roleproperties = Array.Empty<object>() }, manager);
await Send("POST", "Role/Permission/" + adminRole.Id, 400, new[] { new { permetionName = "bad", isselected = true } }, manager);
var employee = await Login("employee");
var job = new { name = "Worker", position = "Nurse", salary = 100, departmentId = dept.DepartmentId };
await Send("POST", "Staff?userId=" + staff.Id, 403, job, employee);
var record = await Send("POST", "Staff?userId=" + staff.Id, 200, job, manager);
await Send("PUT", "Staff/" + record.GetProperty("staffId").GetInt32(), 200, job, manager);
var updated = await Send("PUT", "Staff", 200, new { name = "Changed", salary = 500, position = "Other" }, employee);
Check(updated.GetProperty("salary").GetInt32() == 100 && updated.GetProperty("position").GetString() == "Nurse", "employment protected");
await Send("PUT", "Staff/" + record.GetProperty("staffId").GetInt32(), 403, job, employee);
var creator = await Login("first");
var stranger = await Login("other");
var bill = new { patientId = id, amount = 10 };
var invoice = await Send("POST", "Billing", 200, bill, creator);
var path = "Billing/" + invoice.GetProperty("billingId").GetInt32();
await Send("PUT", path, 404, bill, stranger);
await Send("DELETE", path, 404, jwt: stranger);
Check((await Send("PUT", path, 200, bill, creator)).GetProperty("accountantId").GetInt32() == owner.AccountantId, "bill owner preserved");
await Send("GET", "Billing/patient/" + id, 200, jwt: patient);
if (args.Contains("--phase2"))
{
    await Account("patient2", "Patient");
    await Account("patient3", "Patient");
    var patient2 = await Login("patient2");
    var patient3 = await Login("patient3");
    var before = count;
    // Compare SQL Server metadata to the existing snapshot without opening a connection.
    var sqlOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer().Options;
    await using (var model = new ApplicationDbContext(sqlOptions))
        Check(!model.Database.HasPendingModelChanges(), "SQL Server model matches snapshot");
    Interlocked.Exchange(ref simulateConflict, 1);
    await Send("PUT", $"Inpatient_Admission/discharged/{admissionId}", 409, jwt: clinicianJwt);
    Check(await db.Inpatient_Admissions.AsNoTracking().AnyAsync(i => i.Inpatient_AdmissionId == admissionId &&
        i.DischargeDate == null && i.Appointment.Status == "Admitted"), "discharge and appointment rolled back together");
    await Phase2.Run(db, client, Send, Check, manager, employee, creator, clinicianJwt, otherDoctor,
        patient, patient2, patient3, id, appointmentId, admissionId, doctor, room);
    Console.WriteLine($"PASS: {count - before} Phase 2 checks");
}
await Send("PUT", "Account/ChangeEmail?newemail=pending@example.org", 200, jwt: patient);
Check(await db.Users.AsNoTracking().AnyAsync(u => u.Id == registered.Id && u.Email == email), "email remains unchanged");
await Send("POST", "Account/ForgotPassword?Email=" + email, 200);
await Send("GET", "Account/ConfirmEmailChange?code=" + mail.Code, 400, jwt: patient);
await Send("POST", "Account/ResetPassword", 200, new { email, code = mail.Code, newPassword = password + "x" });
await Send("GET", "Appointment/PatientId", 401, jwt: patient);
await Send("POST", "Authentication/refresh-token", 400, new { token = current });
await Send("POST", "Account/ForgotPassword?Email=" + email, 200);
var valid = mail.Code;
for (int i = 0; i < 5; i++)
    await Send("POST", "Account/ResetPassword", 400, new { email, code = "wrong", newPassword = password });
await Send("POST", "Account/ResetPassword", 400, new { email, code = valid, newPassword = password });
await Send("POST", "Role/ManageRoles/" + staff.Id, 200, new { roleproperties = Array.Empty<object>() }, manager);
await Send("PUT", "Staff", 401, new { name = "No longer staff" }, employee);
await Send("POST", "Role/Permission/" + adminRole.Id, 200,
    new[] { new { permetionName = "Permission.Roles.Edit", isselected = true } }, manager);
await Send("GET", "Staff", 401, jwt: manager);
await Send("GET", "Staff", 403, jwt: await Login("manager"));
for (int i = 0; i < 10; i++)
    await Send("GET", "Account/ResendCode?email=missing@example.org", 200);
await Send("GET", "Account/ResendCode?email=missing@example.org", 429);
Console.WriteLine($"PASS: {count} security and workflow checks");

class TestMail : IEmailService
{
    public string Code { get; private set; } = "";
    public Task SendEmailAsync(string Email, string subject, string body)
    {
        Code = body[^6..];
        return Task.CompletedTask;
    }
}
