using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Foods;
using FitLife360.Core.Security;

namespace FitLife360.Core.Interfaces
{
    /// <summary>
    /// Physical storage of food images under Uploads/foods/{categoryFolder}/{random}.{jpg|png}.
    /// Files are always created new (never overwritten); paths outside the root are rejected.
    /// </summary>
    public interface IFoodImageStorage
    {
        /// <summary>Stores new content under a random file name; returns the site-relative path.</summary>
        string Save(byte[] content, string categoryFolder, string extension);

        /// <summary>Copies an existing image into another category folder (new random name); returns the new path.</summary>
        string CopyToFolder(string relativePath, string categoryFolder);

        void Delete(string relativePath);

        bool Exists(string relativePath);
    }

    /// <summary>Food images: secure upload, details, primary image, delete (Admin + Food Editor).</summary>
    public interface IFoodImageService
    {
        Task<OperationResult<int>> UploadAsync(int foodId, FoodImageUploadInput input, Actor actor);

        Task<OperationResult> UpdateDetailsAsync(int imageId, FoodImageDetailsInput input, Actor actor, byte[] rowVersion = null);

        Task<OperationResult> SetPrimaryAsync(int imageId, Actor actor);

        Task<OperationResult> DeleteAsync(int imageId, Actor actor);
    }
}
