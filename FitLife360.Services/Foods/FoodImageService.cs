using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Media;

namespace FitLife360.Services.Foods
{
    /// <summary>
    /// Food images (Admin + Food Editor). Content is validated and re-encoded by ImageProcessor; files
    /// get random names in the food's category folder; at most 10 images per food; exactly one primary
    /// image whenever the food has images; credit and licence are required. Every change is audited.
    /// </summary>
    public class FoodImageService : ServiceBase, IFoodImageService
    {
        private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png" };

        private readonly IFoodImageStorage _storage;

        public FoodImageService(FitLife360DbContext db, IFoodImageStorage storage)
            : base(db)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public async Task<OperationResult<int>> UploadAsync(int foodId, FoodImageUploadInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var food = await Db.Foods.Include(f => f.Images).Include(f => f.FoodCategory).SingleOrDefaultAsync(f => f.Id == foodId);
            var state = CheckEditable(food);
            if (!state.Succeeded)
            {
                return OperationResult<int>.From(state);
            }

            if (input == null)
            {
                return OperationResult<int>.Invalid("Choose an image file to upload.");
            }

            if (food.Images.Count >= FoodImageRules.MaxImagesPerFood)
            {
                return OperationResult<int>.Invalid("This food already has " + FoodImageRules.MaxImagesPerFood + " images, the maximum. Remove one before adding another.");
            }

            var details = ValidateDetails(input, out var errors);
            var extensionError = CheckFileName(input.FileName);
            if (extensionError != null)
            {
                errors.Insert(0, extensionError);
            }

            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var processed = ImageProcessor.Process(input.Content);
            if (!processed.Succeeded)
            {
                return OperationResult<int>.From(processed);
            }

            var folder = food.FoodCategory.ImageFolder;
            if (!FileSystemFoodImageStorage.IsValidFolder(folder))
            {
                return OperationResult<int>.Conflict("This food's category has no valid image folder. Ask an Admin to check the category.");
            }

            var path = _storage.Save(processed.Value.Content, folder, processed.Value.Extension);
            try
            {
                var makePrimary = input.MakePrimary || !food.Images.Any(i => i.IsPrimary);
                if (makePrimary)
                {
                    foreach (var other in food.Images)
                    {
                        other.IsPrimary = false;
                    }
                }

                var image = new FoodImage
                {
                    Food = food,
                    FilePath = path,
                    ContentType = processed.Value.ContentType,
                    FileSizeBytes = processed.Value.Content.Length,
                    AltText = details.AltText,
                    Credit = details.Credit,
                    License = details.License,
                    SourceUrl = details.SourceUrl,
                    IsPrimary = makePrimary,
                    SortOrder = food.Images.Count == 0 ? 1 : food.Images.Max(i => i.SortOrder) + 1
                };
                food.Images.Add(image);
                Touch(food, actor);
                Audit(food, FoodAuditAction.ImageAdded, actor,
                    details.AltText + " (" + processed.Value.Width + " x " + processed.Value.Height + ", " + details.License + ")" + (makePrimary ? ", primary" : string.Empty));

                var saved = await SaveAsync();
                if (!saved.Succeeded)
                {
                    _storage.Delete(path);
                    return OperationResult<int>.From(saved);
                }

                return OperationResult<int>.Success(image.Id);
            }
            catch
            {
                _storage.Delete(path); // the database never references this file: remove it
                throw;
            }
        }

        public async Task<OperationResult> UpdateDetailsAsync(int imageId, FoodImageDetailsInput input, Actor actor, byte[] rowVersion = null)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var image = await Db.FoodImages.Include(i => i.Food).SingleOrDefaultAsync(i => i.Id == imageId);
            if (image == null)
            {
                return OperationResult.NotFound("Image not found.");
            }

            var state = CheckEditable(image.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            var details = ValidateDetails(input, out var errors);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            if (image.AltText == details.AltText && image.Credit == details.Credit &&
                image.License == details.License && image.SourceUrl == details.SourceUrl)
            {
                return OperationResult.Success();
            }

            image.AltText = details.AltText;
            image.Credit = details.Credit;
            image.License = details.License;
            image.SourceUrl = details.SourceUrl;
            ExpectRowVersion(image, rowVersion);
            Touch(image.Food, actor);
            Audit(image.Food, FoodAuditAction.ImageUpdated, actor, details.AltText + " (" + details.License + ")");
            return await SaveAsync();
        }

        public async Task<OperationResult> SetPrimaryAsync(int imageId, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var image = await Db.FoodImages.Include(i => i.Food.Images).SingleOrDefaultAsync(i => i.Id == imageId);
            if (image == null)
            {
                return OperationResult.NotFound("Image not found.");
            }

            var state = CheckEditable(image.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            if (image.IsPrimary)
            {
                return OperationResult.Success();
            }

            foreach (var other in image.Food.Images)
            {
                other.IsPrimary = other.Id == image.Id;
            }

            Touch(image.Food, actor);
            Audit(image.Food, FoodAuditAction.PrimaryImageChanged, actor, image.AltText);
            return await SaveAsync();
        }

        public async Task<OperationResult> DeleteAsync(int imageId, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var image = await Db.FoodImages.Include(i => i.Food.Images).SingleOrDefaultAsync(i => i.Id == imageId);
            if (image == null)
            {
                return OperationResult.NotFound("Image not found.");
            }

            var food = image.Food;
            var state = CheckEditable(food);
            if (!state.Succeeded)
            {
                return state;
            }

            if (food.Status == FoodStatus.Published && food.Images.Count == 1)
            {
                return OperationResult.Conflict("A published food must keep a primary image. Upload a replacement first, or unpublish the food.");
            }

            if (image.IsPrimary)
            {
                var successor = food.Images.Where(i => i.Id != image.Id).OrderBy(i => i.SortOrder).ThenBy(i => i.Id).FirstOrDefault();
                if (successor != null)
                {
                    successor.IsPrimary = true;
                }
            }

            var path = image.FilePath;
            var details = image.AltText;
            Db.FoodImages.Remove(image);
            Touch(food, actor);
            Audit(food, FoodAuditAction.ImageRemoved, actor, details);

            var saved = await SaveAsync();
            if (saved.Succeeded)
            {
                // The database no longer references the file; remove it only now (after commit).
                TryDelete(path);
            }

            return saved;
        }

        /// <summary>
        /// The file checks alone (name + actual content), so a form can report a bad file in the same
        /// round as its other field errors. Returns null when the file is acceptable. Upload repeats them.
        /// </summary>
        public static string CheckFile(string fileName, byte[] content)
        {
            var nameError = CheckFileName(fileName);
            if (nameError != null)
            {
                return nameError;
            }

            var processed = ImageProcessor.Process(content);
            return processed.Succeeded ? null : processed.Errors.FirstOrDefault();
        }

        // ------------------------------------------------------------------ helpers

        private static string CheckFileName(string fileName)
        {
            var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
            return !string.IsNullOrEmpty(fileName) && !AllowedExtensions.Contains(extension)
                ? "Only JPG and PNG images can be uploaded."
                : null;
        }

        private sealed class CleanDetails
        {
            public string AltText;
            public string Credit;
            public string License;
            public string SourceUrl;
        }

        private static CleanDetails ValidateDetails(FoodImageDetailsInput input, out List<string> errors)
        {
            errors = new List<string>();
            var details = new CleanDetails
            {
                AltText = TextNormalizer.Clean(input?.AltText),
                Credit = TextNormalizer.Clean(input?.Credit),
                SourceUrl = TextNormalizer.Clean(input?.SourceUrl)
            };

            if (details.AltText == null)
            {
                errors.Add("Alt text (a short description of the image) is required.");
            }
            else if (details.AltText.Length > 250)
            {
                errors.Add("Alt text can be at most 250 characters.");
            }

            if (details.Credit == null)
            {
                errors.Add("Credit is required before an image can be saved.");
            }
            else if (details.Credit.Length > 250)
            {
                errors.Add("Credit can be at most 250 characters.");
            }

            var license = TextNormalizer.Clean(input?.License);
            if (license == null)
            {
                errors.Add("Licence is required before an image can be saved.");
            }
            else if (!FoodImageRules.Licenses.Contains(license))
            {
                errors.Add("Choose one of the listed licences.");
            }
            else if (license == FoodImageRules.LicenseOther)
            {
                var other = TextNormalizer.Clean(input.LicenseOther);
                if (other == null)
                {
                    errors.Add("Describe the licence when you choose \"Other\".");
                }
                else if (other.Length > FoodImageRules.MaxLicenseOtherLength)
                {
                    errors.Add("The licence description can be at most " + FoodImageRules.MaxLicenseOtherLength + " characters.");
                }
                else
                {
                    details.License = FoodImageRules.ComposeLicense(license, other);
                }
            }
            else
            {
                details.License = license;
            }

            if (details.SourceUrl != null)
            {
                if (details.SourceUrl.Length > 500)
                {
                    errors.Add("Source URL can be at most 500 characters.");
                }
                else if (!Uri.TryCreate(details.SourceUrl, UriKind.Absolute, out var uri) ||
                         (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    errors.Add("Source URL must be a full web address starting with http:// or https://.");
                }
            }

            return details;
        }

        private void TryDelete(string path)
        {
            try
            {
                _storage.Delete(path);
            }
            catch (IOException)
            {
                // A locked or already-missing file must not fail the request; the row is gone.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
