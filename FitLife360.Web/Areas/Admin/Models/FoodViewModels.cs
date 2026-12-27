using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Web;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;

namespace FitLife360.Web.Areas.Admin.Models
{
    public enum FoodEditorTab
    {
        Overview,
        Names,
        Varieties,
        Images,
        Nutrition,
        Benefits,
        Precautions,
        ProteinInformation,
        References
    }

    public class FoodsIndexViewModel
    {
        public string Query { get; set; }

        public int? CategoryId { get; set; }

        public FoodStatus? Status { get; set; }

        public NutritionDataFilter Nutrition { get; set; }

        public int Page { get; set; }

        public int PageSize { get; set; }

        public AdminFoodList List { get; set; }

        public IReadOnlyList<FoodCategory> Categories { get; set; } = new List<FoodCategory>();

        public int TotalPages => PageSize <= 0 ? 0 : (List.TotalCount + PageSize - 1) / PageSize;

        public int FirstItem => List.TotalCount == 0 ? 0 : ((Page - 1) * PageSize) + 1;

        public int LastItem => Math.Min(Page * PageSize, List.TotalCount);

        public static string NutritionText(AdminFoodListItem item)
        {
            if (item.HasVerifiedPrimaryProfile)
            {
                return "Verified" + (string.IsNullOrEmpty(item.NutritionSourceShortName) ? string.Empty : " · " + item.NutritionSourceShortName);
            }

            if (item.HasUnverifiedProfile)
            {
                return "Awaiting verification";
            }

            return item.HasAnyProfile ? "Not verified" : "No data yet";
        }
    }

    /// <summary>
    /// Base64 round-trip for optimistic concurrency tokens rendered in hidden fields. A tampered
    /// value becomes an all-zero token, which can never match a real row: the save conflicts
    /// instead of silently overwriting someone else's change.
    /// </summary>
    public static class RowVersionTokens
    {
        public static string ToBase64(byte[] rowVersion)
        {
            return rowVersion == null || rowVersion.Length == 0 ? null : Convert.ToBase64String(rowVersion);
        }

        /// <summary>Null = no check requested (adding a row, or a form without a token).</summary>
        public static byte[] FromBase64(string rowVersion)
        {
            if (string.IsNullOrEmpty(rowVersion))
            {
                return null;
            }

            try
            {
                var bytes = Convert.FromBase64String(rowVersion);
                return bytes.Length == 0 ? null : bytes;
            }
            catch (FormatException)
            {
                return new byte[8];
            }
        }
    }

    /// <summary>Add food and the Overview tab. Annotations give instant feedback; FoodService remains the authority.</summary>
    public class FoodFormViewModel
    {
        public static readonly IReadOnlyList<KeyValuePair<string, string>> ErrorFields = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("Food name", nameof(Name)),
            new KeyValuePair<string, string>("category", nameof(CategoryId)),
            new KeyValuePair<string, string>("Scientific", nameof(ScientificName)),
            new KeyValuePair<string, string>("Description", nameof(Description))
        };

        [Required(ErrorMessage = "Food name is required.")]
        [StringLength(150, ErrorMessage = "Food name can be at most 150 characters.")]
        [Display(Name = "Name (English)")]
        public string Name { get; set; }

        [Required(ErrorMessage = "Choose an active category.")]
        [Display(Name = "Category")]
        public int? CategoryId { get; set; }

        [StringLength(200, ErrorMessage = "Scientific name can be at most 200 characters.")]
        [Display(Name = "Scientific name")]
        public string ScientificName { get; set; }

        [StringLength(4000, ErrorMessage = "Description can be at most 4000 characters.")]
        [DataType(DataType.MultilineText)]
        public string Description { get; set; }

        /// <summary>Base64 row version as rendered, for optimistic concurrency.</summary>
        public string RowVersion { get; set; }

        public FoodInput ToInput()
        {
            return new FoodInput { Name = Name, CategoryId = CategoryId ?? 0, ScientificName = ScientificName, Description = Description };
        }

        public byte[] RowVersionBytes()
        {
            return RowVersionTokens.FromBase64(RowVersion);
        }

        public static FoodFormViewModel From(FoodEditorData data)
        {
            return new FoodFormViewModel
            {
                Name = data.Name,
                CategoryId = data.CategoryId,
                ScientificName = data.ScientificName,
                Description = data.Description,
                RowVersion = RowVersionTokens.ToBase64(data.RowVersion)
            };
        }
    }

    public class FoodNameFormViewModel
    {
        public static readonly IReadOnlyList<KeyValuePair<string, string>> ErrorFields = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("Transliteration", nameof(Transliteration)),
            new KeyValuePair<string, string>("language", nameof(LanguageId)),
            new KeyValuePair<string, string>("name", nameof(Name))
        };

        /// <summary>Set when editing an existing name.</summary>
        public int? NameId { get; set; }

        [Required(ErrorMessage = "Choose a language.")]
        [Display(Name = "Language")]
        public int? LanguageId { get; set; }

        [Required(ErrorMessage = "Name is required.")]
        [StringLength(200, ErrorMessage = "Name can be at most 200 characters.")]
        public string Name { get; set; }

        [StringLength(200, ErrorMessage = "Transliteration can be at most 200 characters.")]
        [Display(Name = "Latin spelling")]
        public string Transliteration { get; set; }

        [Display(Name = "Make this the primary name for its language")]
        public bool IsPrimary { get; set; }

        /// <summary>Base64 row version of the name being edited (null when adding).</summary>
        public string RowVersion { get; set; }

        public FoodNameInput ToInput()
        {
            return new FoodNameInput { LanguageId = LanguageId ?? 0, Name = Name, Transliteration = Transliteration, IsPrimary = IsPrimary };
        }

        public byte[] RowVersionBytes()
        {
            return RowVersionTokens.FromBase64(RowVersion);
        }

        public static FoodNameFormViewModel From(FoodNameRow row)
        {
            return new FoodNameFormViewModel
            {
                NameId = row.Id,
                LanguageId = row.LanguageId,
                Name = row.Name,
                Transliteration = row.Transliteration,
                IsPrimary = row.IsPrimary,
                RowVersion = RowVersionTokens.ToBase64(row.RowVersion)
            };
        }
    }

    public class FoodVarietyFormViewModel
    {
        public static readonly IReadOnlyList<KeyValuePair<string, string>> ErrorFields = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("description", nameof(Description)),
            new KeyValuePair<string, string>("variety", nameof(Name))
        };

        public int? VarietyId { get; set; }

        [Required(ErrorMessage = "Variety name is required.")]
        [StringLength(150, ErrorMessage = "Variety name can be at most 150 characters.")]
        public string Name { get; set; }

        [StringLength(1000, ErrorMessage = "Variety description can be at most 1000 characters.")]
        [DataType(DataType.MultilineText)]
        public string Description { get; set; }

        [Range(0, 1000, ErrorMessage = "Display order must be between 0 and 1000.")]
        [Display(Name = "Display order")]
        public int SortOrder { get; set; }

        /// <summary>Base64 row version of the variety being edited (null when adding).</summary>
        public string RowVersion { get; set; }

        public FoodVarietyInput ToInput()
        {
            return new FoodVarietyInput { Name = Name, Description = Description, SortOrder = SortOrder };
        }

        public byte[] RowVersionBytes()
        {
            return RowVersionTokens.FromBase64(RowVersion);
        }

        public static FoodVarietyFormViewModel From(FoodVarietyRow row)
        {
            return new FoodVarietyFormViewModel
            {
                VarietyId = row.Id,
                Name = row.Name,
                Description = row.Description,
                SortOrder = row.SortOrder,
                RowVersion = RowVersionTokens.ToBase64(row.RowVersion)
            };
        }
    }

    /// <summary>Upload (new image) or edit details (ImageId set). The file is validated by content in the service.</summary>
    public class FoodImageFormViewModel
    {
        public static readonly IReadOnlyList<KeyValuePair<string, string>> ErrorFields = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("Alt text", nameof(AltText)),
            new KeyValuePair<string, string>("Credit", nameof(Credit)),
            new KeyValuePair<string, string>("Describe the licence", nameof(LicenseOther)),
            new KeyValuePair<string, string>("licence description", nameof(LicenseOther)),
            new KeyValuePair<string, string>("Licence", nameof(License)),
            new KeyValuePair<string, string>("Source URL", nameof(SourceUrl)),
            new KeyValuePair<string, string>("image", nameof(Image)),
            new KeyValuePair<string, string>("JPG", nameof(Image)),
            new KeyValuePair<string, string>("WebP", nameof(Image)),
            new KeyValuePair<string, string>("file", nameof(Image)),
            new KeyValuePair<string, string>("MB", nameof(Image)),
            new KeyValuePair<string, string>("pixels", nameof(Image))
        };

        public int? ImageId { get; set; }

        [Display(Name = "Image file")]
        public HttpPostedFileBase Image { get; set; }

        [Required(ErrorMessage = "Alt text (a short description of the image) is required.")]
        [StringLength(250, ErrorMessage = "Alt text can be at most 250 characters.")]
        [Display(Name = "Alt text")]
        public string AltText { get; set; }

        [Required(ErrorMessage = "Credit is required before an image can be saved.")]
        [StringLength(250, ErrorMessage = "Credit can be at most 250 characters.")]
        public string Credit { get; set; }

        [Required(ErrorMessage = "Licence is required before an image can be saved.")]
        [Display(Name = "Licence")]
        public string License { get; set; }

        [StringLength(FoodImageRules.MaxLicenseOtherLength, ErrorMessage = "The licence description can be at most 140 characters.")]
        [Display(Name = "Describe the licence")]
        public string LicenseOther { get; set; }

        [StringLength(500, ErrorMessage = "Source URL can be at most 500 characters.")]
        [Url(ErrorMessage = "Source URL must be a full web address starting with http:// or https://.")]
        [Display(Name = "Source URL")]
        public string SourceUrl { get; set; }

        [Display(Name = "Use as the primary (public) image")]
        public bool MakePrimary { get; set; }

        /// <summary>Base64 row version of the image being edited (null when uploading).</summary>
        public string RowVersion { get; set; }

        public FoodImageDetailsInput ToDetails()
        {
            return new FoodImageDetailsInput { AltText = AltText, Credit = Credit, License = License, LicenseOther = LicenseOther, SourceUrl = SourceUrl };
        }

        public byte[] RowVersionBytes()
        {
            return RowVersionTokens.FromBase64(RowVersion);
        }

        public static FoodImageFormViewModel From(FoodImageRow row)
        {
            FoodImageRules.SplitLicense(row.License, out var license, out var other);
            return new FoodImageFormViewModel
            {
                ImageId = row.Id,
                AltText = row.AltText,
                Credit = row.Credit,
                License = license,
                LicenseOther = other,
                SourceUrl = row.SourceUrl,
                MakePrimary = row.IsPrimary,
                RowVersion = RowVersionTokens.ToBase64(row.RowVersion)
            };
        }
    }

    /// <summary>The food editor (all tabs share the header, tabs and editor data).</summary>
    public class FoodEditorViewModel
    {
        /// <summary>The approved nutrient catalogue size (6 headline + 11 vitamins + 10 minerals).</summary>
        public const int ApprovedNutrientCount = 27;
        public FoodEditorData Data { get; set; }

        public FoodEditorTab Tab { get; set; }

        public bool IsAdmin { get; set; }

        public bool IsArchived => Data.Status == FoodStatus.Archived;

        public IReadOnlyList<FoodCategory> Categories { get; set; } = new List<FoodCategory>();

        public FoodFormViewModel Overview { get; set; }

        public FoodNameFormViewModel NameForm { get; set; }

        public FoodVarietyFormViewModel VarietyForm { get; set; }

        public FoodImageFormViewModel ImageForm { get; set; }

        public NutritionProfileFormViewModel NutritionForm { get; set; }

        public HealthNoteFormViewModel HealthNoteForm { get; set; }

        public FoodReferenceFormViewModel ReferenceForm { get; set; }

        /// <summary>True when the last save was refused because someone else changed the row first.</summary>
        public bool ConflictDetected { get; set; }

        /// <summary>The GET action that shows the current tab (used to reload after a conflict).</summary>
        public string TabActionName
        {
            get
            {
                switch (Tab)
                {
                    case FoodEditorTab.Names: return "Names";
                    case FoodEditorTab.Varieties: return "Varieties";
                    case FoodEditorTab.Images: return "Images";
                    case FoodEditorTab.Nutrition: return "Nutrition";
                    case FoodEditorTab.Benefits: return "Benefits";
                    case FoodEditorTab.Precautions: return "Precautions";
                    case FoodEditorTab.ProteinInformation: return "ProteinInformation";
                    case FoodEditorTab.References: return "References";
                    default: return "Edit";
                }
            }
        }

        public bool CanUploadMore => Data.Images.Count < FoodImageRules.MaxImagesPerFood;

        public string SubtitleNames
        {
            get
            {
                var parts = new[] { Data.TeluguName, Data.HindiName }.Where(s => !string.IsNullOrEmpty(s)).ToList();
                return parts.Count == 0 ? null : string.Join(" · ", parts);
            }
        }

        public static string StatusCss(FoodStatus status)
        {
            switch (status)
            {
                case FoodStatus.Published: return "fl-role-member";
                case FoodStatus.Archived: return "fl-role-admin";
                default: return "fl-role-none";
            }
        }

        public static string ImageKind(string contentType)
        {
            return contentType == "image/png" ? "PNG" : contentType == "image/jpeg" ? "JPG" : (contentType ?? "?");
        }

        public static string AuditText(FoodAuditAction action)
        {
            switch (action)
            {
                case FoodAuditAction.Created: return "Created";
                case FoodAuditAction.Updated: return "Details changed";
                case FoodAuditAction.NameAdded: return "Name added";
                case FoodAuditAction.NameUpdated: return "Name changed";
                case FoodAuditAction.NameRemoved: return "Name removed";
                case FoodAuditAction.VarietyAdded: return "Variety added";
                case FoodAuditAction.VarietyUpdated: return "Variety changed";
                case FoodAuditAction.VarietyRemoved: return "Variety removed";
                case FoodAuditAction.ImageAdded: return "Image added";
                case FoodAuditAction.ImageUpdated: return "Image details changed";
                case FoodAuditAction.ImageRemoved: return "Image deleted";
                case FoodAuditAction.PrimaryImageChanged: return "Primary image changed";
                case FoodAuditAction.ImagesMoved: return "Images moved";
                case FoodAuditAction.Published: return "Published";
                case FoodAuditAction.Unpublished: return "Unpublished";
                case FoodAuditAction.Archived: return "Archived";
                case FoodAuditAction.Restored: return "Restored";
                case FoodAuditAction.DietInfoConfirmed: return "Diet and allergens confirmed";
                default: return action.ToString();
            }
        }
    }

    public class HealthNoteFormViewModel
    {
        public int? NoteId { get; set; }

        [Required(ErrorMessage = "Choose a language.")]
        public int? LanguageId { get; set; }

        [Required(ErrorMessage = "A title is required.")]
        [StringLength(200, ErrorMessage = "A title can be at most 200 characters.")]
        public string Title { get; set; }

        [Required(ErrorMessage = "Evidence-backed information is required.")]
        [StringLength(4000, ErrorMessage = "Information can be at most 4000 characters.")]
        [DataType(DataType.MultilineText)]
        public string Body { get; set; }

        [Required(ErrorMessage = "Choose an active source.")]
        public int? SourceId { get; set; }

        [StringLength(300, ErrorMessage = "Source details can be at most 300 characters.")]
        [Display(Name = "Page, table or section")]
        public string SourceDetail { get; set; }

        [Range(0, 1000, ErrorMessage = "Display order must be between 0 and 1000.")]
        public int SortOrder { get; set; }

        public static HealthNoteFormViewModel From(FitLife360.Core.Foods.FoodHealthNoteRow row)
        {
            return new HealthNoteFormViewModel
            {
                NoteId = row.Id,
                LanguageId = row.LanguageId,
                Title = row.Title,
                Body = row.Body,
                SourceId = row.SourceId,
                SourceDetail = row.SourceDetail,
                SortOrder = row.SortOrder
            };
        }
    }

    public class FoodReferenceFormViewModel
    {
        [Required(ErrorMessage = "Choose an active source.")]
        public int? SourceId { get; set; }

        [StringLength(500, ErrorMessage = "Reference details can be at most 500 characters.")]
        [DataType(DataType.MultilineText)]
        public string Note { get; set; }
    }
}
