using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using FitLife360.Core.Common;
using FitLife360.Core.Foods;

namespace FitLife360.Web.Areas.Admin.Models
{
    public class CategoriesIndexViewModel
    {
        public string Query { get; set; }

        public ActiveFilter Status { get; set; }

        public PagedResult<CategoryListItem> Results { get; set; }

        /// <summary>Admins add and edit categories; Food Editors get a read-only list.</summary>
        public bool IsAdmin { get; set; }
    }

    public class CategoryCreateViewModel
    {
        public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*$";
        public const string SlugMessage = "Use lowercase letters, numbers and single hyphens only.";

        public static readonly IReadOnlyList<KeyValuePair<string, string>> ErrorFields = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("image folder", nameof(ImageFolder)),
            new KeyValuePair<string, string>("slug", nameof(Slug)),
            new KeyValuePair<string, string>("Description", nameof(Description)),
            new KeyValuePair<string, string>("name", nameof(Name))
        };

        [Required]
        [StringLength(100)]
        [Display(Name = "Name (English)")]
        public string Name { get; set; }

        [StringLength(120)]
        [RegularExpression(SlugPattern, ErrorMessage = SlugMessage)]
        [Display(Name = "URL slug")]
        public string Slug { get; set; }

        [StringLength(50)]
        [RegularExpression(SlugPattern, ErrorMessage = SlugMessage)]
        [Display(Name = "Image folder")]
        public string ImageFolder { get; set; }

        [StringLength(1000)]
        [DataType(DataType.MultilineText)]
        public string Description { get; set; }

        [Range(0, 10000)]
        [Display(Name = "Display order")]
        public int SortOrder { get; set; }

        public CategoryInput ToInput()
        {
            return new CategoryInput { Name = Name, Slug = Slug, ImageFolder = ImageFolder, Description = Description, SortOrder = SortOrder };
        }
    }

    public class CategoryEditViewModel
    {
        public static readonly IReadOnlyList<KeyValuePair<string, string>> ErrorFields = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("Description", nameof(Description)),
            new KeyValuePair<string, string>("name", nameof(Name))
        };

        public int Id { get; set; }

        [Required]
        [StringLength(100)]
        [Display(Name = "Name (English)")]
        public string Name { get; set; }

        [StringLength(1000)]
        [DataType(DataType.MultilineText)]
        public string Description { get; set; }

        [Range(0, 10000)]
        [Display(Name = "Display order")]
        public int SortOrder { get; set; }

        public CategoryInput ToInput()
        {
            return new CategoryInput { Name = Name, Description = Description, SortOrder = SortOrder };
        }
    }

    public class CategoryDetailsViewModel
    {
        public CategoryDetails Details { get; set; }

        public CategoryEditViewModel Form { get; set; }

        /// <summary>Admins edit translations and status; Food Editors get a read-only view.</summary>
        public bool IsAdmin { get; set; }
    }
}
