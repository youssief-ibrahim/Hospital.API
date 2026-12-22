using System.ComponentModel.DataAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Hospital.Core.DTO.Authorize
{
    public class Rolepropertie
    {
        public int Id { get; set; }
        [Required]
        public string RoleName { get; set; } = string.Empty;
        public bool isselected { get; set; }
    }
}
