using System.ComponentModel.DataAnnotations;

namespace Hospital.Core.DTO.Staff
{
    public class UpdateStaffNameDTO
    {
        [Required]
        public string Name { get; set; } = string.Empty;
    }
}
