using System.ComponentModel.DataAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Hospital.Core.DTO.Department
{
    public class CreateDepartmentDTO
    {
        [Required]
        public string Name { get; set; } = string.Empty;
    }
}
