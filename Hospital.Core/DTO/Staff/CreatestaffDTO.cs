using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Hospital.Core.DTO.Staff
{
    public class CreatestaffDTO
    {
        [Required]
        public string Name { get; set; } = string.Empty;
        [Required]
        public string Position { get; set; } = string.Empty; // Nurse, Technician, Administrative Staff
        public DateOnly HireDate { get; set; }= DateOnly.FromDateTime(DateTime.Now);

        public int Salary { get; set; }
        [JsonIgnore]
        public int UserId { get; set; }
        public int DepartmentId { get; set; }
    }
}
