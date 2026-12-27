using System.ComponentModel.DataAnnotations;

namespace FitLife360.Web.Models
{
    public class AdminSetupViewModel : RegisterViewModel
    {
        [Required]
        [StringLength(100)]
        [Display(Name = "Setup token")]
        public string SetupToken { get; set; }
    }
}
