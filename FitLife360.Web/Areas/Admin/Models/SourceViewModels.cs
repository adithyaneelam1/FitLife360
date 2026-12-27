using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;

namespace FitLife360.Web.Areas.Admin.Models
{
    public class SourcesIndexViewModel
    {
        public string Query { get; set; }

        public SourceType? Type { get; set; }

        public ActiveFilter Status { get; set; }

        public PagedResult<SourceListItem> Results { get; set; }

        public bool IsAdmin { get; set; }
    }

    public class SourceDetailsViewModel
    {
        public SourceDetails Details { get; set; }

        public bool IsAdmin { get; set; }
    }

    /// <summary>Add/edit form. Annotations give instant feedback; SourceService remains the authority.</summary>
    public class SourceFormViewModel
    {
        /// <summary>Maps service error text to the field it concerns (first match wins).</summary>
        public static readonly IReadOnlyList<KeyValuePair<string, string>> ErrorFields = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("short name", nameof(ShortName)),
            new KeyValuePair<string, string>("Title", nameof(Title)),
            new KeyValuePair<string, string>("Authors", nameof(Authors)),
            new KeyValuePair<string, string>("Organization", nameof(Organization)),
            new KeyValuePair<string, string>("Edition", nameof(Edition)),
            new KeyValuePair<string, string>("DOI", nameof(Doi)),
            new KeyValuePair<string, string>("URL", nameof(Url)),
            new KeyValuePair<string, string>("Notes", nameof(Notes)),
            new KeyValuePair<string, string>("year", nameof(PublicationYear)),
            new KeyValuePair<string, string>("Priority", nameof(Priority)),
            new KeyValuePair<string, string>("source type", nameof(SourceType))
        };

        public int? Id { get; set; }

        [Required]
        [StringLength(50)]
        [Display(Name = "Short name")]
        public string ShortName { get; set; }

        [Required]
        [StringLength(300)]
        public string Title { get; set; }

        [StringLength(500)]
        public string Authors { get; set; }

        [StringLength(300)]
        public string Organization { get; set; }

        [Required(ErrorMessage = "Choose a source type.")]
        [Display(Name = "Type")]
        public SourceType? SourceType { get; set; }

        [StringLength(100)]
        public string Edition { get; set; }

        [Range(1800, 2100, ErrorMessage = "Publication year is not valid.")]
        [Display(Name = "Publication year")]
        public int? PublicationYear { get; set; }

        [StringLength(500)]
        [Url(ErrorMessage = "URL must be a full http(s) address.")]
        [Display(Name = "URL")]
        public string Url { get; set; }

        [StringLength(200)]
        [Display(Name = "DOI")]
        public string Doi { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Accessed on")]
        public DateTime? AccessedOn { get; set; }

        [Range(1, 100, ErrorMessage = "Priority must be between 1 (highest) and 100.")]
        public int Priority { get; set; } = 10;

        [StringLength(2000)]
        [DataType(DataType.MultilineText)]
        [Display(Name = "Notes for editors")]
        public string Notes { get; set; }

        public SourceInput ToInput()
        {
            return new SourceInput
            {
                ShortName = ShortName,
                Title = Title,
                Authors = Authors,
                Organization = Organization,
                SourceType = SourceType ?? Core.Enums.SourceType.Other,
                Edition = Edition,
                PublicationYear = PublicationYear,
                Url = Url,
                Doi = Doi,
                AccessedOnUtc = AccessedOn.HasValue ? DateTime.SpecifyKind(AccessedOn.Value.Date, DateTimeKind.Utc) : (DateTime?)null,
                Priority = Priority,
                Notes = Notes
            };
        }

        public static SourceFormViewModel From(Source source)
        {
            return new SourceFormViewModel
            {
                Id = source.Id,
                ShortName = source.ShortName,
                Title = source.Title,
                Authors = source.Authors,
                Organization = source.Organization,
                SourceType = source.SourceType,
                Edition = source.Edition,
                PublicationYear = source.PublicationYear,
                Url = source.Url,
                Doi = source.Doi,
                AccessedOn = source.AccessedOnUtc?.Date,
                Priority = source.Priority,
                Notes = source.Notes
            };
        }
    }
}
