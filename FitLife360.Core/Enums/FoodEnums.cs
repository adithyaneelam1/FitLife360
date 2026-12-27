namespace FitLife360.Core.Enums
{
    /// <summary>Publication lifecycle of a food. Archive is the "delete" action (soft delete).</summary>
    public enum FoodStatus
    {
        Draft = 0,
        Published = 1,
        Archived = 2
    }

    /// <summary>Verification state of a nutrition profile or health note.</summary>
    public enum VerificationStatus
    {
        Unverified = 0,
        Verified = 1,
        Rejected = 2
    }

    public enum NutrientGroup
    {
        EnergyAndMacronutrients = 0,
        Vitamin = 1,
        Mineral = 2
    }

    public enum HealthNoteType
    {
        Benefit = 0,
        Precaution = 1,
        ProteinInformation = 2
    }

    public enum SourceType
    {
        FoodCompositionTable = 0,
        GovernmentDatabase = 1,
        PeerReviewedJournal = 2,
        Book = 3,
        Website = 4,
        LaboratoryAnalysis = 5,
        Other = 99
    }

    public enum PreparationState
    {
        Raw = 0,
        Cooked = 1,
        Boiled = 2,
        Roasted = 3,
        Fried = 4,
        Dried = 5,
        Other = 99
    }

    /// <summary>Kinds of entries in a nutrition profile's verification history.</summary>
    public enum NutritionProfileAction
    {
        Created = 0,
        Edited = 1,
        Verified = 2,
        Rejected = 3,

        /// <summary>A verified profile was edited, so its verification was cleared.</summary>
        VerificationReset = 4
    }

    /// <summary>Kinds of entries in the food audit log.</summary>
    public enum FoodAuditAction
    {
        Created = 0,
        Updated = 1,
        NameAdded = 10,
        NameUpdated = 11,
        NameRemoved = 12,
        VarietyAdded = 20,
        VarietyUpdated = 21,
        VarietyRemoved = 22,
        HealthNoteAdded = 30,
        HealthNoteUpdated = 31,
        HealthNoteRemoved = 32,
        HealthNoteVerified = 33,
        HealthNoteRejected = 34,
        ReferenceAdded = 40,
        ReferenceRemoved = 41,
        NutritionProfileCreated = 50,
        NutritionProfileUpdated = 51,
        NutritionProfileVerified = 52,
        NutritionProfileRejected = 53,
        PrimaryProfileChanged = 54,
        ImageAdded = 70,
        ImageUpdated = 71,
        ImageRemoved = 72,
        PrimaryImageChanged = 73,
        ImagesMoved = 74,
        Published = 60,
        Unpublished = 61,
        Archived = 62,
        Restored = 63,
        DietInfoConfirmed = 80
    }
}
