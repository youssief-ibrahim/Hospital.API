using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Hospital.Core.DTO.Auth;
using Hospital.Core.IReposatory;
using Hospital.Core.Models;
using Hospital.EF.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Hospital.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [EnableRateLimiting("accounts")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class AccountController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> userManager;
        private readonly ApplicationDbContext context;
        private readonly IDataProtectionProvider protection;
        private readonly IEmailService emailService;
        private readonly IStringLocalizer<AccountController> localizer;

        public AccountController(UserManager<ApplicationUser> userManager, ApplicationDbContext context,
            IDataProtectionProvider protection, IEmailService emailService, IStringLocalizer<AccountController> localizer)
        {
            this.userManager = userManager;
            this.context = context;
            this.protection = protection;
            this.emailService = emailService;
            this.localizer = localizer;
        }

        [HttpPost("Regiser")]
        public async Task<IActionResult> Register(RegisterDTO registerDTO)
        {
            if (await userManager.FindByEmailAsync(registerDTO.Email) != null)
                return BadRequest(localizer["email"].Value);
            if (await userManager.FindByNameAsync(registerDTO.UserName) != null)
                return BadRequest(localizer["username"].Value);

            var user = new ApplicationUser
            {
                Name = registerDTO.Name,
                UserName = registerDTO.UserName,
                Email = registerDTO.Email
            };

            string code;
            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                var result = await userManager.CreateAsync(user, registerDTO.Password);
                if (!result.Succeeded) return IdentityErrors(result);

                code = IssueCode(user, "confirm");
                result = await userManager.AddToRoleAsync(user, "Patient");
                if (!result.Succeeded) return IdentityErrors(result);
                await transaction.CommitAsync();
            }

            await SendConfirmation(registerDTO.Email, code);
            return Ok($"{localizer["accountCreatedCheckEmail"].Value} \"{registerDTO.Email}\" .");
        }

        [HttpGet("ConfirmEmail")]
        public async Task<IActionResult> Confirmmail(string email, string code)
        {
            var user = await userManager.FindByEmailAsync(email);
            if (user == null || !await VerifyCode(user, "confirm", code))
                return BadRequest(localizer["invalidcode"].Value);

            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var result = await userManager.ConfirmEmailAsync(user, token);
            return result.Succeeded ? Ok(localizer["confirmemail"].Value) : IdentityErrors(result);
        }

        [HttpGet("ResendCode")]
        public async Task<IActionResult> ResendCode(string email)
        {
            var user = await userManager.FindByEmailAsync(email);
            if (user != null && !user.EmailConfirmed)
            {
                var code = IssueCode(user, "confirm");
                var result = await userManager.UpdateAsync(user);
                if (!result.Succeeded) return IdentityErrors(result);
                await SendConfirmation(user.Email!, code);
            }
            return Ok($"{localizer["confirmationCodeResent"].Value} \"{email}\"");
        }

        [HttpPut("ChangeEmail")]
        [Authorize]
        public async Task<IActionResult> ChangeEmail([EmailAddress] string newemail)
        {
            var user = await userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();
            if (await userManager.FindByEmailAsync(newemail) != null)
                return BadRequest(localizer["email"].Value);

            var code = IssueCode(user, "change", newemail);
            var result = await userManager.UpdateAsync(user);
            if (!result.Succeeded) return IdentityErrors(result);
            await SendConfirmation(newemail, code);
            return Ok($"{localizer["confirmationCodeResent"].Value} {newemail}");
        }

        [HttpGet("ConfirmEmailChange")]
        [Authorize]
        public async Task<IActionResult> ConfirmEmailChange(string code)
        {
            var user = await userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();
            var newmail = user.RefrenceNewEmail;
            if (string.IsNullOrWhiteSpace(newmail) || !await VerifyCode(user, "change", code))
                return BadRequest(localizer["invalidcode"].Value);
            if (await userManager.FindByEmailAsync(newmail) != null)
                return BadRequest(localizer["email"].Value);

            var token = await userManager.GenerateChangeEmailTokenAsync(user, newmail);
            RevokeSessions(user);
            var result = await userManager.ChangeEmailAsync(user, newmail, token);
            return result.Succeeded ? Ok(localizer["emailChangeSuccess"].Value) : IdentityErrors(result);
        }

        [HttpPut("ChangePassword")]
        [Authorize]
        public async Task<IActionResult> changePassword([FromQuery] string? currentPassword, [FromQuery] string? newpassword,
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ChangePasswordDTO? body = null)
        {
            if (body != null)
            {
                currentPassword = body.CurrentPassword;
                newpassword = body.NewPassword;
            }
            if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newpassword) ||
                currentPassword == newpassword) return BadRequest(localizer["badRequest"].Value);
            var user = await userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            ClearCode(user);
            RevokeSessions(user);
            var result = await userManager.ChangePasswordAsync(user, currentPassword, newpassword);
            return result.Succeeded ? Ok(localizer["passwordChangedSuccessfully"].Value) : IdentityErrors(result);
        }

        [HttpPost("ForgotPassword")]
        public async Task<IActionResult> ForgetPassword(string Email)
        {
            var user = await userManager.FindByEmailAsync(Email);
            if (user != null && user.EmailConfirmed)
            {
                var code = IssueCode(user, "reset");
                if ((await userManager.UpdateAsync(user)).Succeeded)
                    await emailService.SendEmailAsync(user.Email!, localizer["resetPasswordCodeTitle"].Value,
                        $"{localizer["resetPasswordCodeMessage"].Value} {code}");
            }
            return Ok($"{localizer["passwordResetCodeSent"].Value} {Email}");
        }

        [HttpPost("ResetPassword")]
        public async Task<IActionResult> ResetPassword([FromQuery] string? Email, [FromQuery] string? code,
            [FromQuery] string? NewPassword, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ResetPassword? body = null)
        {
            if (body != null)
            {
                Email = body.Email;
                code = body.Code;
                NewPassword = body.NewPassword;
            }
            if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(NewPassword))
                return BadRequest(localizer["badRequest"].Value);
            var user = await userManager.FindByEmailAsync(Email);
            if (user == null || !await VerifyCode(user, "reset", code))
                return BadRequest(localizer["invalidcode"].Value);

            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            RevokeSessions(user);
            var result = await userManager.ResetPasswordAsync(user, token, NewPassword);
            return result.Succeeded ? Ok(localizer["passwordResetSuccess"].Value) : IdentityErrors(result);
        }

        private Task SendConfirmation(string email, string code) =>
            emailService.SendEmailAsync(email, localizer["confirmationEmail"].Value,
                $"{localizer["confirmEmailCode"].Value} {code}");

        private IDataProtector CodeProtector(ApplicationUser user, string purpose) =>
            protection.CreateProtector("Hospital.OTP", purpose, user.Id.ToString(), user.SecurityStamp!,
                user.RefrenceNewEmail ?? user.Email!);

        private string IssueCode(ApplicationUser user, string purpose, string? newEmail = null)
        {
            user.RefrenceNewEmail = newEmail;
            var code = RandomNumberGenerator.GetInt32(1000000).ToString("D6");
            user.Code = "5:" + CodeProtector(user, purpose).Protect(code);
            user.CodeExpiry = DateTime.UtcNow.AddMinutes(5);
            return code;
        }

        private async Task<bool> VerifyCode(ApplicationUser user, string purpose, string code)
        {
            var parts = user.Code?.Split(':', 2);
            if (parts == null || parts.Length != 2 || !int.TryParse(parts[0], out var attempts) ||
                attempts <= 0 || user.CodeExpiry == null || user.CodeExpiry <= DateTime.UtcNow)
                return false;
            try
            {
                if (CodeProtector(user, purpose).Unprotect(parts[1]) == code)
                {
                    // Identity saves the cleared challenge together with the account change.
                    ClearCode(user);
                    return true;
                }
            }
            catch (CryptographicException)
            {
                // Wrong purpose or invalid protected payload.
            }
            if (attempts == 1) ClearCode(user);
            else user.Code = $"{attempts - 1}:{parts[1]}";
            await userManager.UpdateAsync(user);
            return false;
        }

        private static void ClearCode(ApplicationUser user)
        {
            user.Code = null;
            user.CodeExpiry = null;
            user.RefrenceNewEmail = null;
        }

        private static void RevokeSessions(ApplicationUser user)
        {
            foreach (var token in user.RefreshTokens.Where(t => t.RevokedOn == null))
                token.RevokedOn = DateTime.UtcNow;
        }

        private IActionResult IdentityErrors(IdentityResult result)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return BadRequest(ModelState);
        }
    }
}
