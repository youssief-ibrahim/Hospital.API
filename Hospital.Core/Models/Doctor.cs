using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Hospital.Core.Models
{
    public class Doctor
    {
        public int DoctorId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Specialty { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public bool IsAvailable { get; set; }
        

        // navigation propirty
        public int UserId { get; set; }
        [ForeignKey("UserId")]
        public ApplicationUser User { get; set; } = null!;
        public int DepartmentId { get; set; }
        [ForeignKey("DepartmentId")]
        public Department Department { get; set; } = null!;

        public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
        public ICollection<Laboratory> Laboratories { get; set; } = new List<Laboratory>();
        public ICollection<Inpatient_Admission> Inpatient_Admissions { get; set; } = new List<Inpatient_Admission>();
    }
}
