using System.ComponentModel.DataAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Hospital.Core.DTO.Authorize
{
    public class PermetionProperties
    {
        [Required]
        public string PermetionName { get; set; } = string.Empty;
        public bool isselected { get; set; }
    }
}
