using Hospital.API.Filtter;
using Microsoft.EntityFrameworkCore;
using AutoMapper.QueryableExtensions;
using AutoMapper;
using Hospital.Core.DTO.Room;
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
    public class RoomController : ControllerBase
    {
        private readonly IGenericReposatory<Room> Genroom;
        private readonly IGenericReposatory<Department> GenDept;
        private readonly IStringLocalizer<RoomController> localizer;

        private readonly IMapper mapper;
        public RoomController(IGenericReposatory<Room> Genroom, IMapper mapper, IGenericReposatory<Department> GenDept, IStringLocalizer<RoomController> localizer)
        {
            this.Genroom = Genroom;
            this.mapper = mapper;
            this.localizer = localizer;
            this.GenDept = GenDept;
        }
        private IQueryable<AllRoomDTO> Rooms()
        {
            return Genroom.GetQueryable().AsNoTracking().ProjectTo<AllRoomDTO>(mapper.ConfigurationProvider);
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Doctor")]
        public async Task<IActionResult> Getall()
        {
            return Ok(await Rooms().ToListAsync());
        }
        [HttpGet("{id}")]
        [Authorize(Roles = "Admin,Doctor")]
        public async Task<IActionResult> Getbyid(int id)
        {
            var data = await Rooms().FirstOrDefaultAsync(s => s.RoomId == id);
            if (data == null) return NotFound("Room not found");
            return Ok(data);
        }
        [HttpGet("RoomNumber")]
        [Authorize(Roles = "Admin,Doctor")]
        public async Task<IActionResult> Getroomname(int roomnum)
         {
            var data = await Rooms().FirstOrDefaultAsync(s => s.RoomNumber == roomnum);
            if (data == null) return NotFound("Room not found");
            return Ok(data);
         }
        [HttpGet("AllRoomAvilable")]
        [Authorize(Roles = "Admin,Doctor")]
        public async Task<IActionResult> Roomavilabee()
        {
            return Ok(await Rooms().Where(r => r.IsAvailable && r.OccupiedBeds < r.Capacity).ToListAsync());
        }

        [HttpPost]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Admin", Policy = "Permission.Rooms.Create")]
        public async Task<IActionResult> Createroom(CreateRoomDTO createroom)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var deptid = await GenDept.GetById(d => d.DepartmentId == createroom.DepartmentId);
            if (deptid == null) return NotFound("Department not found");

            if (await Genroom.GetQueryable().AnyAsync(r => r.RoomNumber == createroom.RoomNumber))
                return Conflict("Room number already exists");
            var room = mapper.Map<Room>(createroom);
            await Genroom.Create(room);
            await Genroom.SaveAsync(HttpContext.RequestAborted);

            return Ok(mapper.Map<AllRoomDTO>(room));
        }
        [HttpPut("{id}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Admin", Policy = "Permission.Rooms.Edit")]
        public async Task<IActionResult> Updateroom(int id,CreateRoomDTO updateroom)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var room = await Genroom.GetById(s => s.RoomId == id);
            if (room == null) return NotFound("Room not found");

            var deptid = await GenDept.GetById(d => d.DepartmentId == updateroom.DepartmentId);
            if (deptid == null) return NotFound("Department not found");

            if (await Genroom.GetQueryable().AnyAsync(r => r.RoomId != id && r.RoomNumber == updateroom.RoomNumber))
                return Conflict("Room number already exists");
            var occupied = await Rooms().Where(r => r.RoomId == id).Select(r => r.OccupiedBeds).SingleAsync();
            if (occupied > updateroom.Capacity) return Conflict("Capacity cannot be less than occupancy");
            if (occupied > 0 && room.DepartmentId != updateroom.DepartmentId)
                return Conflict("Cannot transfer an occupied room to another department");

            mapper.Map(updateroom, room);
            await Genroom.SaveAsync(HttpContext.RequestAborted);

            return Ok(await Rooms().SingleAsync(r => r.RoomId == id));
        }
        [HttpDelete("{id}")]
        [ServiceFilter<BusinessTransactionFilter>]
        [Authorize(Roles = "Admin", Policy = "Permission.Rooms.Delete")]
        public async Task<IActionResult> Deleteroom(int id)
        {
            var room = await Genroom.GetById(s => s.RoomId == id);
            if (room == null) return NotFound("Room not found");

            if (await Genroom.GetQueryable().AnyAsync(r => r.RoomId == id && r.Inpatient_Admissions.Any()))
                return Conflict("Room has admission history");
            Genroom.delete(room);
            await Genroom.SaveAsync(HttpContext.RequestAborted);

            var res = mapper.Map<AllRoomDTO>(room);
            return Ok(res);
        }
    }
}
