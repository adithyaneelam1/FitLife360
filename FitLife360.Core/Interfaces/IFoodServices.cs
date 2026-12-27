using System.Collections.Generic;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Foods;
using FitLife360.Core.Security;

namespace FitLife360.Core.Interfaces
{
    /// <summary>Food content management (Admin + Food Editor; publish/archive: Admin only).</summary>
    public interface IFoodService
    {
        Task<OperationResult<int>> CreateAsync(FoodInput input, Actor actor);

        Task<OperationResult> UpdateAsync(int foodId, FoodInput input, byte[] rowVersion, Actor actor);

        Task<OperationResult<int>> AddNameAsync(int foodId, FoodNameInput input, Actor actor);

        Task<OperationResult> UpdateNameAsync(int nameId, FoodNameInput input, Actor actor, byte[] rowVersion = null);

        Task<OperationResult> RemoveNameAsync(int nameId, Actor actor);

        Task<OperationResult<int>> AddVarietyAsync(int foodId, FoodVarietyInput input, Actor actor);

        Task<OperationResult> UpdateVarietyAsync(int varietyId, FoodVarietyInput input, Actor actor, byte[] rowVersion = null);

        Task<OperationResult> RemoveVarietyAsync(int varietyId, Actor actor);

        Task<OperationResult<int>> AddHealthNoteAsync(int foodId, HealthNoteInput input, Actor actor);

        Task<OperationResult> UpdateHealthNoteAsync(int noteId, HealthNoteInput input, Actor actor);

        Task<OperationResult> RemoveHealthNoteAsync(int noteId, Actor actor);

        Task<OperationResult> VerifyHealthNoteAsync(int noteId, Actor actor);

        Task<OperationResult> RejectHealthNoteAsync(int noteId, string reason, Actor actor);

        Task<OperationResult> AddReferenceAsync(int foodId, int sourceId, string note, Actor actor);

        Task<OperationResult> RemoveReferenceAsync(int foodId, int sourceId, Actor actor);

        Task<IReadOnlyList<PublishCheck>> GetPublishChecklistAsync(int foodId);

        Task<OperationResult> PublishAsync(int foodId, Actor actor);

        Task<OperationResult> UnpublishAsync(int foodId, Actor actor);

        Task<OperationResult> ArchiveAsync(int foodId, Actor actor);

        Task<OperationResult> RestoreAsync(int foodId, Actor actor);

        Task<AdminFoodList> GetAdminListAsync(AdminFoodListCriteria criteria);

        /// <summary>Editor data for the admin food editor; null when the food does not exist.</summary>
        Task<FoodEditorData> GetEditorAsync(int foodId);
    }

    /// <summary>Nutrition profile entry and the two-person verification workflow.</summary>
    public interface INutritionProfileService
    {
        Task<OperationResult<int>> CreateAsync(int foodId, NutritionProfileInput input, Actor actor);

        Task<OperationResult> UpdateAsync(int profileId, NutritionProfileInput input, byte[] rowVersion, Actor actor);

        Task<OperationResult> VerifyAsync(int profileId, byte[] rowVersion, string note, Actor actor);

        Task<OperationResult> RejectAsync(int profileId, byte[] rowVersion, string note, Actor actor);

        Task<OperationResult> SetPrimaryAsync(int profileId, Actor actor);

        Task<IReadOnlyList<ProfileHistoryItem>> GetHistoryAsync(int profileId);

        Task<IReadOnlyList<VerificationQueueItem>> GetVerificationQueueAsync(Actor actor);

        /// <summary>Read-only list of a food's nutrition profiles (primary first).</summary>
        Task<IReadOnlyList<NutritionProfileRow>> GetProfilesForFoodAsync(int foodId);

        /// <summary>One profile with all active nutrients; null when it does not exist.</summary>
        Task<NutritionProfileEdit> GetForEditAsync(int profileId);
    }

    /// <summary>Public, read-only: only published foods with a verified primary nutrition profile.</summary>
    public interface IFoodSearchService
    {
        Task<FoodSearchResult> SearchAsync(FoodSearchCriteria criteria);

        Task<FoodDetails> GetPublicDetailsAsync(string slug);

        Task<IReadOnlyList<PublicFoodCategory>> GetPublicCategoriesAsync(string languageCode);

        Task<PublicFoodCategory> GetPublicCategoryAsync(string slug, string languageCode);

        Task<IReadOnlyList<FoodComparisonOption>> GetComparisonOptionsAsync();

        /// <summary>Every public food with its names and verified values, by name.</summary>
        Task<IReadOnlyList<FoodNutrition>> GetPublicNutritionAsync();
    }

    public interface IFoodComparisonService
    {
        Task<OperationResult<FoodComparison>> CompareAsync(string firstSlug, string secondSlug);
    }

    public interface ICategoryService
    {
        Task<IReadOnlyList<FoodCategory>> ListAsync(bool includeInactive);

        Task<PagedResult<CategoryListItem>> SearchAsync(CategoryListCriteria criteria);

        /// <summary>Null when the category does not exist.</summary>
        Task<CategoryDetails> GetDetailsAsync(int categoryId);

        /// <summary>Admin only; permanent, and only when no food uses the category (else deactivate).</summary>
        Task<OperationResult> DeleteAsync(int categoryId, Actor actor);

        Task<OperationResult<int>> CreateAsync(CategoryInput input, Actor actor);

        Task<OperationResult> UpdateAsync(int categoryId, CategoryInput input, Actor actor);

        Task<OperationResult> SetActiveAsync(int categoryId, bool isActive, Actor actor);

        Task<OperationResult> SetTranslationAsync(int categoryId, int languageId, string name, Actor actor);

        Task<OperationResult> RemoveTranslationAsync(int categoryId, int languageId, Actor actor);
    }

    public interface ISourceService
    {
        Task<IReadOnlyList<Source>> ListAsync(bool includeInactive);

        Task<PagedResult<SourceListItem>> SearchAsync(SourceListCriteria criteria);

        /// <summary>Null when the source does not exist.</summary>
        Task<SourceDetails> GetDetailsAsync(int sourceId);

        Task<OperationResult<int>> CreateAsync(SourceInput input, Actor actor);

        Task<OperationResult> UpdateAsync(int sourceId, SourceInput input, Actor actor);

        Task<OperationResult> SetActiveAsync(int sourceId, bool isActive, Actor actor);

        Task<OperationResult> DeleteAsync(int sourceId, Actor actor);
    }
}
