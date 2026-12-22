using Hospital.Core.DTO.Auth;
using Hospital.Core.IReposatory;
using Hospital.Core.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hospital.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class AuthenticationController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> userManager;
        private readonly RoleManager<ApplicationRole> roleManager;
        private readonly ITokenReposatory tokenService;
        private readonly IStringLocalizer<AuthenticationController> localizer;
        public AuthenticationController(UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager, ITokenReposatory tokenService, IStringLocalizer<AuthenticationController> localizer)
        {
            this.userManager = userManager;
            this.roleManager = roleManager;
            this.tokenService = tokenService;
            this.localizer = localizer;
        }
        [HttpPost("login")]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("accounts")]
        public async Task<IActionResult> Login(LoginDTO dto, [FromServices] SignInManager<ApplicationUser> signInManager)
        {
            var user = await userManager.FindByNameAsync(dto.UserName);
            if (user == null || !(await signInManager.CheckPasswordSignInAsync(user, dto.Password, true)).Succeeded)
                return BadRequest(localizer["invalidpassword"].Value);

            return await IssueSession(user);
        }

        [HttpGet("Remember_me")]
        public async Task<IActionResult> RememberMe()
        {
            return await Renew(Request.Cookies["refreshToken"], false);
        }

        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            var token = Request.Cookies["refreshToken"];
            if (string.IsNullOrEmpty(token))
                return BadRequest(localizer["tokenisrequired"].Value);

            Response.Cookies.Delete("refreshToken");
            if (!await tokenService.RevokeRefreshTokenAsync(token, userManager))
                return BadRequest(localizer["tokeninvalidoralreadyrevoked"].Value);
            return Ok(localizer["loggedoutsuccessfully"].Value);
        }

        [HttpPost("refresh-token")]
        public async Task<IActionResult> RefreshToken([FromQuery] string? refreshToken,
            [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] RevokeToken? body = null)
        {
            // Existing query clients keep their token. JSON and cookie clients receive a rotated token.
            return await Renew(body?.Token ?? refreshToken ?? Request.Cookies["refreshToken"],
                body?.Token != null || refreshToken == null);
        }

        private async Task<IActionResult> Renew(string? token, bool rotate)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Contains(':') || token.Length > 256)
                return BadRequest(localizer["invalidrefreshtoken"].Value);

            var digest = Hospital.Core.Models.RefreshToken.Digest(token);
            var user = await userManager.Users.SingleOrDefaultAsync(u =>
                u.RefreshTokens.Any(t => t.Token == digest || t.Token == token));
            var stored = user?.RefreshTokens.FirstOrDefault(t => t.Token == digest || t.Token == token);
            if (user == null || stored == null || !stored.IsActive || !user.EmailConfirmed ||
                await userManager.IsLockedOutAsync(user))
                return BadRequest(localizer["invalidorrevokedrefreshtoken"].Value);

            if (rotate)
            {
                stored.RevokedOn = DateTime.UtcNow;
                return await IssueSession(user);
            }
            return await SessionResponse(user, token, DateTime.SpecifyKind(stored.ExpireOn, DateTimeKind.Utc));
        }

        private async Task<IActionResult> IssueSession(ApplicationUser user)
        {
            var refresh = tokenService.GenerateRefreshToken();
            var token = refresh.Token;
            refresh.Token = Hospital.Core.Models.RefreshToken.Digest(token);
            user.RefreshTokens.Add(refresh);
            if (!(await userManager.UpdateAsync(user)).Succeeded)
                return Conflict(localizer["invalidrefreshtoken"].Value);

            SetRefreshTokenInCookie(token, refresh.ExpireOn);
            return await SessionResponse(user, token, refresh.ExpireOn);
        }

        private async Task<IActionResult> SessionResponse(ApplicationUser user, string token, DateTime expires)
        {
            return Ok(new TokenResnoseDTO
            {
                Token = await tokenService.GenerateJwtToken(user, userManager, roleManager),
                RefreshToken = token,
                RefreshTokenExpires = expires,
                IsAuthanticated = true
            });
        }

        [HttpPost("revoke-token")]
        public async Task<IActionResult> RevokeToken([FromBody] RevokeToken model)
        {
            var token = model.Token ?? Request.Cookies["refreshToken"];

            if (string.IsNullOrEmpty(token))
                return BadRequest(localizer["tokenisrequired"].Value);

            var result = await tokenService.RevokeRefreshTokenAsync(token, userManager);

            if (!result)
                return BadRequest(localizer["tokeninvalidoralreadyrevoked"].Value);

            return Ok(localizer["tokenrevoked"].Value);
        }

        private void SetRefreshTokenInCookie(string token, DateTime expire)
        {
            var options = new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Expires = expire
            };

            Response.Cookies.Append("refreshToken", token, options);
        }
    }
}
