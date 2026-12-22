using System.ComponentModel.DataAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Hospital.Core.DTO.Doctor
{
    public class CreateDoctorDTO
    {
        [Required]
        public string Name { get; set; } = string.Empty;
        [Required]
        public string Specialty { get; set; } = string.Empty;
        [Required]
        public string Gender { get; set; } = string.Empty;
        public bool IsAvailable { get; set; }
        [JsonIgnore]
        public int UserId { get; set; }
        public int DepartmentId { get; set; }
    }
}
