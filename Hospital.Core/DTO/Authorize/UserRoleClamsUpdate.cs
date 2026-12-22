using System.ComponentModel.DataAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Hospital.Core.DTO.Authorize
{
    public class UserRoleClamsUpdate
    {
        [Required]
        public List<Rolepropertie>? Roleproperties { get; set; }

    }
}
