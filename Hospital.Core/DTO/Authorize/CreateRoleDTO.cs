using System.ComponentModel.DataAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Hospital.Core.DTO.Authorize
{
    public class CreateRoleDTO
    {
        [Required]
        public string Name { get; set; } = string.Empty;
    }
}
