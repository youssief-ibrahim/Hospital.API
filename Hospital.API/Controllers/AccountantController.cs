using Hospital.API.Filtter;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using AutoMapper;
using Hospital.Core.DTO.Accountant;
using Hospital.Core.DTO.Staff;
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
    public class AccountantController : ControllerBase
    {
        private readonly IGenericReposatory<Accountant> GensAccountant;

        private readonly IMapper mapper;

        private readonly IStringLocalizer<AccountantController> localizer;

        public AccountantController(IGenericReposatory<Accountant> GensAccountant, IMapper mapper, IStringLocalizer<AccountantController> localizer)
        {
            this.GensAccountant = GensAccountant;
            this.mapper = mapper;
            this.localizer = localizer;
        }
        [HttpGet]
        [Authorize(Roles = "Admin", Policy = "Permission.Accountant.View")]
        public async Task<IActionResult> Getall()
        {
            var res = await GensAccountant.GetAll();
            if(res.Count==0) return NotFound("No Accountants found");
            var data = mapper.Map<List<AllAccountantDTO>>(res);
            return Ok(data);
        }
        [HttpGet("{id}")]
        [Authorize(Roles = "Admin", Policy = "Permission.Accountant.View")]
        public async Task<IActionResult> Getbyid(int id)
        {
            var res = await GensAccountant.GetById(s => s.AccountantId == id);
            if (res == null) return NotFound("Accountant not found");
            var data = mapper.Map<AllAccountantDTO>(res);
            return Ok(data);
        }
        [HttpGet("Me")]
        [Authorize(Roles = "Accountant")]
        public async Task<IActionResult> GetMyProfile()
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var profile = await GensAccountant.GetById(p => p.UserId == userId);
            if (profile == null) return NotFound("Accountant not found");
            return Ok(mapper.Map<AllAccountantDTO>(profile));
        }

        [HttpPost]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Accountant")]
        public async Task<IActionResult> CreateAccountant(CreateAccountantDTO createAccountant)
        {
            if(!ModelState.IsValid)
                return BadRequest(ModelState);
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();

            if (await GensAccountant.GetQueryable().AnyAsync(p => p.UserId == userId))
                return Conflict("Accountant profile already exists");
            var accountant = mapper.Map<Accountant>(createAccountant);
            accountant.UserId = userId;

            await GensAccountant.Create(accountant);
            await GensAccountant.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllAccountantDTO>(accountant);
            return Ok(res);
        }

        [HttpPut]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Accountant")]
        public async Task<IActionResult> CUpdateAccountant(CreateAccountantDTO updateAccountant)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();

            var accountant = await GensAccountant.GetById(p => p.UserId == userId);
            if (accountant == null) return NotFound("Accountant not found");
            mapper.Map(updateAccountant, accountant);

            await GensAccountant.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllAccountantDTO>(accountant);
            return Ok(res);
        }
        [HttpDelete("{id}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Admin", Policy = "Permission.Accountant.Delete")]
        public async Task<IActionResult> DeleteAccountant(int id)
        {
            var accountant = await GensAccountant.GetById(a => a.AccountantId == id);
            if (accountant == null) return NotFound("Accountant not found");

            if (await GensAccountant.GetById(a => a.AccountantId == id && a.Billings.Any()) != null)
                return Conflict("Accountant has associated bills");

            GensAccountant.delete(accountant);
            await GensAccountant.SaveAsync(HttpContext.RequestAborted);
            return Ok("Accountant deleted successfully");
        }
    }
}
