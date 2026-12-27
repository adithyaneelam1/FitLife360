using System.ComponentModel.DataAnnotations;

namespace FitLife360.Core.Enums
{
    public enum YogaStyle
    {
        Hatha = 0,
        Vinyasa = 1,
        Ashtanga = 2,
        Iyengar = 3,
        Yin = 4,
        Restorative = 5,
        Kundalini = 6,
        Power = 7,
        Prenatal = 8,
        Pranayama = 9,
        Other = 99
    }

    /// <summary>Whether a class has ended follows from its start and duration, so it is not stored.</summary>
    public enum YogaClassStatus
    {
        Draft = 0,
        Published = 1,
        Cancelled = 2
    }

    public enum YogaBookingStatus
    {
        Booked = 0,
        Cancelled = 1
    }

    public enum WellnessContentType
    {
        Article = 0,
        [Display(Name = "Guided meditation")]
        Meditation = 1,
        [Display(Name = "Breathing exercise")]
        Breathing = 2
    }
}
