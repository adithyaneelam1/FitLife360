using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;

namespace FitLife360.Services.Foods
{
    /// <summary>
    /// Food content management. Admins and Food Editors add/edit; only Admins verify notes,
    /// publish, unpublish, archive (= delete) and restore. Every change is audited.
    /// </summary>
    public class FoodService : ServiceBase, IFoodService
    {
        private readonly IFoodImageStorage _imageStorage;

        public FoodService(FitLife360DbContext db)
            : this(db, null)
        {
        }

        /// <param name="imageStorage">Needed to move a food's images when its category (and so its image folder) changes.</param>
        public FoodService(FitLife360DbContext db, IFoodImageStorage imageStorage)
            : base(db)
        {
            _imageStorage = imageStorage;
        }

        // =====================================================================
        // Food
        // =====================================================================

        public async Task<OperationResult<int>> CreateAsync(FoodInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var name = TextNormalizer.Clean(input?.Name);
            var errors = ValidateFood(input, name);
            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            if (!await Db.FoodCategories.AnyAsync(c => c.Id == input.CategoryId && c.IsActive))
            {
                return OperationResult<int>.Invalid("Choose an active category.");
            }

            var food = new Food
            {
                FoodCategoryId = input.CategoryId,
                Name = name,
                Slug = await UniqueSlugAsync(name, null),
                ScientificName = TextNormalizer.Clean(input.ScientificName),
                Description = TextNormalizer.Clean(input.Description),
                Status = FoodStatus.Draft,
                CreatedByUserId = actor.UserId,
                UpdatedByUserId = actor.UserId
            };

            // The English primary name always mirrors Food.Name, so English search works uniformly.
            food.Names.Add(new FoodName
            {
                LanguageId = await LanguageIdAsync(Language.EnglishCode),
                Name = name,
                Transliteration = TextNormalizer.FoldForSearch(name),
                IsPrimary = true
            });

            Db.Foods.Add(food);
            Audit(food, FoodAuditAction.Created, actor, "Created \"" + name + "\".");

            var saved = await SaveAsync();
            return saved.Succeeded ? OperationResult<int>.Success(food.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateAsync(int foodId, FoodInput input, byte[] rowVersion, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var food = await Db.Foods
                .Include(f => f.Names.Select(n => n.Language))
                .Include(f => f.Images)
                .Include(f => f.FoodCategory)
                .SingleOrDefaultAsync(f => f.Id == foodId);
            var state = CheckEditable(food);
            if (!state.Succeeded)
            {
                return state;
            }

            var name = TextNormalizer.Clean(input?.Name);
            var errors = ValidateFood(input, name);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            string newImageFolder = null;
            if (input.CategoryId != food.FoodCategoryId)
            {
                var newCategory = await Db.FoodCategories.AsNoTracking()
                    .Where(c => c.Id == input.CategoryId && c.IsActive)
                    .Select(c => new { c.ImageFolder })
                    .SingleOrDefaultAsync();
                if (newCategory == null)
                {
                    return OperationResult.Invalid("Choose an active category.");
                }

                newImageFolder = newCategory.ImageFolder;
            }

            ExpectRowVersion(food, rowVersion);

            var changes = new List<string>();
            if (food.Name != name)
            {
                changes.Add("name");
                var englishPrimary = food.Names.FirstOrDefault(n => n.IsPrimary && n.Language.Code == Language.EnglishCode);
                if (englishPrimary != null)
                {
                    englishPrimary.Name = name;
                    englishPrimary.Transliteration = TextNormalizer.FoldForSearch(name);
                }

                food.Name = name;
            }

            List<MovedImage> moved = null;
            if (food.FoodCategoryId != input.CategoryId)
            {
                changes.Add("category");
                if (food.Images.Count > 0 && !string.Equals(newImageFolder, food.FoodCategory.ImageFolder, StringComparison.Ordinal))
                {
                    var copied = CopyImagesToFolder(food, newImageFolder);
                    if (!copied.Succeeded)
                    {
                        return copied;
                    }

                    moved = copied.Value;
                    Audit(food, FoodAuditAction.ImagesMoved, actor,
                        "Moved " + moved.Count + (moved.Count == 1 ? " image" : " images") + " from " + food.FoodCategory.ImageFolder + " to " + newImageFolder + ".");
                }

                food.FoodCategoryId = input.CategoryId; // EF fixes up the FoodCategory navigation from the key
            }

            var scientific = TextNormalizer.Clean(input.ScientificName);
            if (food.ScientificName != scientific)
            {
                changes.Add("scientific name");
                food.ScientificName = scientific;
            }

            var description = TextNormalizer.Clean(input.Description);
            if (food.Description != description)
            {
                changes.Add("description");
                food.Description = description;
            }

            if (changes.Count == 0)
            {
                return OperationResult.Success();
            }

            Touch(food, actor);
            Audit(food, FoodAuditAction.Updated, actor, "Changed " + string.Join(", ", changes) + ".");

            OperationResult saved;
            try
            {
                saved = await SaveAsync();
            }
            catch
            {
                DeleteFiles(moved?.Select(m => m.NewPath));
                throw;
            }

            if (moved != null)
            {
                // Old files are removed only after the database points at the new copies;
                // on failure the new copies are removed and the old files stay untouched.
                DeleteFiles(saved.Succeeded ? moved.Select(m => m.OldPath) : moved.Select(m => m.NewPath));
            }

            return saved;
        }

        private sealed class MovedImage
        {
            public string OldPath;
            public string NewPath;
        }

        /// <summary>Copies every image into the new folder (new random names) and repoints the rows; never touches the originals.</summary>
        private OperationResult<List<MovedImage>> CopyImagesToFolder(Food food, string folder)
        {
            if (_imageStorage == null)
            {
                return OperationResult<List<MovedImage>>.Conflict("Image storage is not available, so the category of a food with images cannot be changed.");
            }

            var moved = new List<MovedImage>();
            foreach (var image in food.Images.OrderBy(i => i.Id))
            {
                try
                {
                    if (!_imageStorage.Exists(image.FilePath))
                    {
                        throw new FileNotFoundException("Missing image file.", image.FilePath);
                    }

                    var newPath = _imageStorage.CopyToFolder(image.FilePath, folder);
                    moved.Add(new MovedImage { OldPath = image.FilePath, NewPath = newPath });
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                {
                    DeleteFiles(moved.Select(m => m.NewPath));
                    return OperationResult<List<MovedImage>>.Conflict(
                        "The image \"" + image.AltText + "\" could not be moved to the new category folder, so nothing was changed. " +
                        "Remove or re-upload that image, then try again.");
                }
            }

            foreach (var m in moved)
            {
                food.Images.Single(i => i.FilePath == m.OldPath).FilePath = m.NewPath;
            }

            return OperationResult<List<MovedImage>>.Success(moved);
        }

        private void DeleteFiles(IEnumerable<string> paths)
        {
            if (paths == null || _imageStorage == null)
            {
                return;
            }

            foreach (var path in paths)
            {
                try
                {
                    _imageStorage.Delete(path);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Best effort: a leftover file is harmless; a failed request is not.
                }
            }
        }

        // =====================================================================
        // Names & translations
        // =====================================================================

        public async Task<OperationResult<int>> AddNameAsync(int foodId, FoodNameInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var food = await Db.Foods.Include(f => f.Names).SingleOrDefaultAsync(f => f.Id == foodId);
            var state = CheckEditable(food);
            if (!state.Succeeded)
            {
                return OperationResult<int>.From(state);
            }

            var language = await Db.Languages.SingleOrDefaultAsync(l => l.Id == input.LanguageId && l.IsActive);
            if (language == null)
            {
                return OperationResult<int>.Invalid("Choose an active language.");
            }

            var name = TextNormalizer.Clean(input.Name);
            var transliteration = TextNormalizer.FoldForSearch(input.Transliteration);
            var errors = ValidateName(name, transliteration);
            if (food.Names.Any(n => n.LanguageId == language.Id && string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add("This food already has the " + language.Name + " name \"" + name + "\".");
            }

            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var sameLanguage = food.Names.Where(n => n.LanguageId == language.Id).ToList();
            var makePrimary = input.IsPrimary || sameLanguage.Count == 0;
            if (makePrimary)
            {
                if (language.Code == Language.EnglishCode && sameLanguage.Any(n => n.IsPrimary))
                {
                    return OperationResult<int>.Invalid("The English primary name is the food's main name. Edit it instead of replacing it.");
                }

                sameLanguage.ForEach(n => n.IsPrimary = false);
            }

            var entity = new FoodName { Food = food, LanguageId = language.Id, Name = name, Transliteration = transliteration, IsPrimary = makePrimary };
            food.Names.Add(entity);
            Touch(food, actor);
            Audit(food, FoodAuditAction.NameAdded, actor, language.Name + ": " + name);

            var saved = await SaveAsync();
            return saved.Succeeded ? OperationResult<int>.Success(entity.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateNameAsync(int nameId, FoodNameInput input, Actor actor, byte[] rowVersion = null)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var entity = await Db.FoodNames.Include(n => n.Food.Names).Include(n => n.Language).SingleOrDefaultAsync(n => n.Id == nameId);
            if (entity == null)
            {
                return OperationResult.NotFound("Name not found.");
            }

            var state = CheckEditable(entity.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            if (input.LanguageId != 0 && input.LanguageId != entity.LanguageId)
            {
                return OperationResult.Invalid("A name's language cannot be changed. Remove it and add it in the other language.");
            }

            var name = TextNormalizer.Clean(input.Name);
            var transliteration = TextNormalizer.FoldForSearch(input.Transliteration);
            var errors = ValidateName(name, transliteration);
            if (entity.Food.Names.Any(n => n.Id != entity.Id && n.LanguageId == entity.LanguageId && string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add("This food already has the " + entity.Language.Name + " name \"" + name + "\".");
            }

            var isEnglishPrimary = entity.IsPrimary && entity.Language.Code == Language.EnglishCode;
            if (isEnglishPrimary && !input.IsPrimary)
            {
                errors.Add("The English primary name cannot be demoted; it is the food's main name.");
            }

            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            if (input.IsPrimary && !entity.IsPrimary)
            {
                if (entity.Language.Code == Language.EnglishCode)
                {
                    return OperationResult.Invalid("Edit the food's main name instead of choosing another English primary name.");
                }

                foreach (var other in entity.Food.Names.Where(n => n.LanguageId == entity.LanguageId))
                {
                    other.IsPrimary = false;
                }

                entity.IsPrimary = true;
            }

            entity.Name = name;
            entity.Transliteration = isEnglishPrimary ? TextNormalizer.FoldForSearch(name) : transliteration;
            if (isEnglishPrimary)
            {
                entity.Food.Name = name;
            }

            ExpectRowVersion(entity, rowVersion);
            Touch(entity.Food, actor);
            Audit(entity.Food, FoodAuditAction.NameUpdated, actor, entity.Language.Name + ": " + name);
            return await SaveAsync();
        }

        public async Task<OperationResult> RemoveNameAsync(int nameId, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var entity = await Db.FoodNames.Include(n => n.Food.Names).Include(n => n.Language).SingleOrDefaultAsync(n => n.Id == nameId);
            if (entity == null)
            {
                return OperationResult.NotFound("Name not found.");
            }

            var state = CheckEditable(entity.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            if (entity.IsPrimary && entity.Language.Code == Language.EnglishCode)
            {
                return OperationResult.Invalid("The English primary name is the food's main name and cannot be removed.");
            }

            var food = entity.Food;
            if (entity.IsPrimary)
            {
                var successor = food.Names.FirstOrDefault(n => n.Id != entity.Id && n.LanguageId == entity.LanguageId);
                if (successor != null)
                {
                    successor.IsPrimary = true;
                }
            }

            // Capture before Remove: EF6 clears the removed entity's navigation properties.
            var details = entity.Language.Name + ": " + entity.Name;
            Db.FoodNames.Remove(entity);
            Touch(food, actor);
            Audit(food, FoodAuditAction.NameRemoved, actor, details);
            return await SaveAsync();
        }

        // =====================================================================
        // Varieties
        // =====================================================================

        public async Task<OperationResult<int>> AddVarietyAsync(int foodId, FoodVarietyInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var food = await Db.Foods.Include(f => f.Varieties).SingleOrDefaultAsync(f => f.Id == foodId);
            var state = CheckEditable(food);
            if (!state.Succeeded)
            {
                return OperationResult<int>.From(state);
            }

            var name = TextNormalizer.Clean(input?.Name);
            var errors = ValidateVariety(name, input?.Description);
            if (name != null && food.Varieties.Any(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add("This food already has a variety named \"" + name + "\".");
            }

            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var variety = new FoodVariety { Food = food, Name = name, Description = TextNormalizer.Clean(input.Description), SortOrder = input.SortOrder };
            food.Varieties.Add(variety);
            Touch(food, actor);
            Audit(food, FoodAuditAction.VarietyAdded, actor, name);

            var saved = await SaveAsync();
            return saved.Succeeded ? OperationResult<int>.Success(variety.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateVarietyAsync(int varietyId, FoodVarietyInput input, Actor actor, byte[] rowVersion = null)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var variety = await Db.FoodVarieties.Include(v => v.Food.Varieties).SingleOrDefaultAsync(v => v.Id == varietyId);
            if (variety == null)
            {
                return OperationResult.NotFound("Variety not found.");
            }

            var state = CheckEditable(variety.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            var name = TextNormalizer.Clean(input?.Name);
            var errors = ValidateVariety(name, input?.Description);
            if (name != null && variety.Food.Varieties.Any(v => v.Id != varietyId && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add("This food already has a variety named \"" + name + "\".");
            }

            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            variety.Name = name;
            variety.Description = TextNormalizer.Clean(input.Description);
            variety.SortOrder = input.SortOrder;
            ExpectRowVersion(variety, rowVersion);
            Touch(variety.Food, actor);
            Audit(variety.Food, FoodAuditAction.VarietyUpdated, actor, name);
            return await SaveAsync();
        }

        public async Task<OperationResult> RemoveVarietyAsync(int varietyId, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var variety = await Db.FoodVarieties.Include(v => v.Food).SingleOrDefaultAsync(v => v.Id == varietyId);
            if (variety == null)
            {
                return OperationResult.NotFound("Variety not found.");
            }

            var state = CheckEditable(variety.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            if (await Db.NutritionProfiles.AnyAsync(p => p.FoodVarietyId == varietyId))
            {
                return OperationResult.Conflict("This variety has nutrition profiles and cannot be removed.");
            }

            var food = variety.Food;
            Db.FoodVarieties.Remove(variety);
            Touch(food, actor);
            Audit(food, FoodAuditAction.VarietyRemoved, actor, variety.Name);
            return await SaveAsync();
        }

        // =====================================================================
        // Benefits, precautions & protein information
        // =====================================================================

        public async Task<OperationResult<int>> AddHealthNoteAsync(int foodId, HealthNoteInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var food = await Db.Foods.SingleOrDefaultAsync(f => f.Id == foodId);
            var state = CheckEditable(food);
            if (!state.Succeeded)
            {
                return OperationResult<int>.From(state);
            }

            var errors = await ValidateHealthNoteAsync(input);
            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var note = new FoodHealthNote
            {
                Food = food,
                NoteType = input.NoteType,
                LanguageId = input.LanguageId,
                Title = TextNormalizer.Clean(input.Title),
                Body = input.Body.Trim(),
                SourceId = input.SourceId,
                SourceDetail = TextNormalizer.Clean(input.SourceDetail),
                SortOrder = input.SortOrder,
                VerificationStatus = VerificationStatus.Unverified,
                CreatedByUserId = actor.UserId,
                UpdatedByUserId = actor.UserId
            };
            Db.FoodHealthNotes.Add(note);
            Touch(food, actor);
            Audit(food, FoodAuditAction.HealthNoteAdded, actor, input.NoteType + ": " + note.Title);

            var saved = await SaveAsync();
            return saved.Succeeded ? OperationResult<int>.Success(note.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateHealthNoteAsync(int noteId, HealthNoteInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var note = await Db.FoodHealthNotes.Include(n => n.Food).SingleOrDefaultAsync(n => n.Id == noteId);
            if (note == null)
            {
                return OperationResult.NotFound("Note not found.");
            }

            var state = CheckEditable(note.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            var errors = await ValidateHealthNoteAsync(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            note.NoteType = input.NoteType;
            note.LanguageId = input.LanguageId;
            note.Title = TextNormalizer.Clean(input.Title);
            note.Body = input.Body.Trim();
            note.SourceId = input.SourceId;
            note.SourceDetail = TextNormalizer.Clean(input.SourceDetail);
            note.SortOrder = input.SortOrder;
            note.UpdatedByUserId = actor.UserId;

            // Any edit needs a fresh review.
            note.VerificationStatus = VerificationStatus.Unverified;
            note.VerifiedByUserId = null;
            note.VerifiedAtUtc = null;

            Touch(note.Food, actor);
            Audit(note.Food, FoodAuditAction.HealthNoteUpdated, actor, note.NoteType + ": " + note.Title);
            return await SaveAsync();
        }

        public async Task<OperationResult> RemoveHealthNoteAsync(int noteId, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var note = await Db.FoodHealthNotes.Include(n => n.Food).SingleOrDefaultAsync(n => n.Id == noteId);
            if (note == null)
            {
                return OperationResult.NotFound("Note not found.");
            }

            var state = CheckEditable(note.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            var food = note.Food;
            Db.FoodHealthNotes.Remove(note);
            Touch(food, actor);
            Audit(food, FoodAuditAction.HealthNoteRemoved, actor, note.NoteType + ": " + note.Title);
            return await SaveAsync();
        }

        public async Task<OperationResult> VerifyHealthNoteAsync(int noteId, Actor actor)
        {
            var note = await Db.FoodHealthNotes.Include(n => n.Food).SingleOrDefaultAsync(n => n.Id == noteId);
            var check = await CheckNoteReviewAsync(note, actor, "verify");
            if (!check.Succeeded)
            {
                return check;
            }

            if (note.SourceId == null)
            {
                return OperationResult.Invalid("A note must cite a source before it can be verified.");
            }

            note.VerificationStatus = VerificationStatus.Verified;
            note.VerifiedByUserId = actor.UserId;
            note.VerifiedAtUtc = DateTime.UtcNow;
            Audit(note.Food, FoodAuditAction.HealthNoteVerified, actor, note.NoteType + ": " + note.Title);
            return await SaveAsync();
        }

        public async Task<OperationResult> RejectHealthNoteAsync(int noteId, string reason, Actor actor)
        {
            var note = await Db.FoodHealthNotes.Include(n => n.Food).SingleOrDefaultAsync(n => n.Id == noteId);
            var check = await CheckNoteReviewAsync(note, actor, "reject");
            if (!check.Succeeded)
            {
                return check;
            }

            var cleanReason = TextNormalizer.Clean(reason);
            if (cleanReason == null || cleanReason.Length > 900)
            {
                return OperationResult.Invalid("Enter a rejection reason of up to 900 characters.");
            }

            note.VerificationStatus = VerificationStatus.Rejected;
            note.VerifiedByUserId = null;
            note.VerifiedAtUtc = null;
            Audit(note.Food, FoodAuditAction.HealthNoteRejected, actor,
                "health-note:" + note.Id + "|reason:" + cleanReason);
            return await SaveAsync();
        }

        // =====================================================================
        // References
        // =====================================================================

        public async Task<OperationResult> AddReferenceAsync(int foodId, int sourceId, string note, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var food = await Db.Foods.Include(f => f.References).SingleOrDefaultAsync(f => f.Id == foodId);
            var state = CheckEditable(food);
            if (!state.Succeeded)
            {
                return state;
            }

            var source = await Db.Sources.SingleOrDefaultAsync(s => s.Id == sourceId && s.IsActive);
            if (source == null)
            {
                return OperationResult.Invalid("Choose an active source.");
            }

            if (food.References.Any(r => r.SourceId == sourceId))
            {
                return OperationResult.Invalid("This source is already a reference for this food.");
            }

            var cleanNote = TextNormalizer.Clean(note);
            if (cleanNote != null && cleanNote.Length > 500)
            {
                return OperationResult.Invalid("The reference note can be at most 500 characters.");
            }

            food.References.Add(new FoodReference
            {
                Food = food,
                SourceId = sourceId,
                Note = cleanNote,
                SortOrder = food.References.Count + 1,
                CreatedAtUtc = DateTime.UtcNow
            });
            Touch(food, actor);
            Audit(food, FoodAuditAction.ReferenceAdded, actor, source.ShortName);
            return await SaveAsync();
        }

        public async Task<OperationResult> RemoveReferenceAsync(int foodId, int sourceId, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var reference = await Db.FoodReferences.Include(r => r.Food).Include(r => r.Source)
                .SingleOrDefaultAsync(r => r.FoodId == foodId && r.SourceId == sourceId);
            if (reference == null)
            {
                return OperationResult.NotFound("Reference not found.");
            }

            var state = CheckEditable(reference.Food);
            if (!state.Succeeded)
            {
                return state;
            }

            var food = reference.Food;
            var profileCount = await Db.NutritionProfiles.CountAsync(p => p.FoodId == foodId && p.SourceId == sourceId);
            var noteCount = await Db.FoodHealthNotes.CountAsync(n => n.FoodId == foodId && n.SourceId == sourceId);
            if (profileCount > 0 || noteCount > 0)
            {
                return OperationResult.Conflict("This source is cited by " +
                    (profileCount > 0 && noteCount > 0 ? "nutrition profiles and health notes" : profileCount > 0 ? "a nutrition profile" : "a health note") +
                    ". Keep it in the food references.");
            }

            var referenceCount = await Db.FoodReferences.CountAsync(r => r.FoodId == foodId);
            if (food.Status == FoodStatus.Published && referenceCount <= 1)
            {
                return OperationResult.Conflict("A published food must keep at least one reference. Add another reference or unpublish the food first.");
            }

            var sourceName = reference.Source.ShortName; // before Remove (EF6 clears navigation properties)
            Db.FoodReferences.Remove(reference);
            Touch(food, actor);
            Audit(food, FoodAuditAction.ReferenceRemoved, actor, sourceName);
            return await SaveAsync();
        }

        // =====================================================================
        // Publishing
        // =====================================================================

        public async Task<IReadOnlyList<PublishCheck>> GetPublishChecklistAsync(int foodId)
        {
            var snapshot = await LoadSnapshotAsync(foodId);
            return snapshot == null ? new List<PublishCheck>() : FoodPublishingRules.Evaluate(snapshot);
        }

        public async Task<OperationResult> PublishAsync(int foodId, Actor actor)
        {
            var auth = RequireAdmin(actor, "publish foods");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var food = await Db.Foods.SingleOrDefaultAsync(f => f.Id == foodId);
            if (food == null)
            {
                return OperationResult.NotFound("Food not found.");
            }

            if (food.Status == FoodStatus.Published)
            {
                return OperationResult.Conflict("This food is already published.");
            }

            var checks = FoodPublishingRules.Evaluate(await LoadSnapshotAsync(foodId));
            if (!FoodPublishingRules.CanPublish(checks))
            {
                return OperationResult.Invalid(checks.Where(c => !c.Passed).Select(c => "Not ready to publish: " + c.Label + "."));
            }

            food.Status = FoodStatus.Published;
            food.PublishedAtUtc = DateTime.UtcNow;
            Touch(food, actor);
            Audit(food, FoodAuditAction.Published, actor, null);
            return await SaveAsync();
        }

        public async Task<OperationResult> UnpublishAsync(int foodId, Actor actor)
        {
            var auth = RequireAdmin(actor, "unpublish foods");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var food = await Db.Foods.SingleOrDefaultAsync(f => f.Id == foodId);
            if (food == null)
            {
                return OperationResult.NotFound("Food not found.");
            }

            if (food.Status != FoodStatus.Published)
            {
                return OperationResult.Conflict("Only a published food can be unpublished.");
            }

            food.Status = FoodStatus.Draft;
            Touch(food, actor);
            Audit(food, FoodAuditAction.Unpublished, actor, null);
            return await SaveAsync();
        }

        public async Task<OperationResult> ArchiveAsync(int foodId, Actor actor)
        {
            var auth = RequireAdmin(actor, "delete (archive) foods");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var food = await Db.Foods.SingleOrDefaultAsync(f => f.Id == foodId);
            if (food == null)
            {
                return OperationResult.NotFound("Food not found.");
            }

            if (food.Status == FoodStatus.Archived)
            {
                return OperationResult.Conflict("This food is already archived.");
            }

            food.Status = FoodStatus.Archived;
            Touch(food, actor);
            Audit(food, FoodAuditAction.Archived, actor, null);
            return await SaveAsync();
        }

        public async Task<OperationResult> RestoreAsync(int foodId, Actor actor)
        {
            var auth = RequireAdmin(actor, "restore foods");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var food = await Db.Foods.SingleOrDefaultAsync(f => f.Id == foodId);
            if (food == null)
            {
                return OperationResult.NotFound("Food not found.");
            }

            if (food.Status != FoodStatus.Archived)
            {
                return OperationResult.Conflict("Only an archived food can be restored.");
            }

            food.Status = FoodStatus.Draft;
            Touch(food, actor);
            Audit(food, FoodAuditAction.Restored, actor, "Restored as draft.");
            return await SaveAsync();
        }

        // =====================================================================
        // Admin list
        // =====================================================================

        public async Task<AdminFoodList> GetAdminListAsync(AdminFoodListCriteria criteria)
        {
            criteria = criteria ?? new AdminFoodListCriteria();
            var page = criteria.Page < 1 ? 1 : criteria.Page;
            var pageSize = criteria.PageSize < 1 ? 25 : Math.Min(criteria.PageSize, 100);
            var teluguId = await LanguageIdAsync(Language.TeluguCode);
            var hindiId = await LanguageIdAsync(Language.HindiCode);

            IQueryable<Food> all = Db.Foods.AsNoTracking();
            var result = new AdminFoodList
            {
                CountAll = await all.CountAsync(),
                CountPublished = await all.CountAsync(f => f.Status == FoodStatus.Published),
                CountDraft = await all.CountAsync(f => f.Status == FoodStatus.Draft),
                CountArchived = await all.CountAsync(f => f.Status == FoodStatus.Archived),
                CountAwaitingVerification = await all.CountAsync(f => f.NutritionProfiles.Any(p => p.VerificationStatus == VerificationStatus.Unverified))
            };

            var query = all;
            var text = TextNormalizer.Clean(criteria.Query);
            if (text != null)
            {
                var folded = TextNormalizer.FoldForSearch(text);
                query = query.Where(f => f.Name.Contains(text) || f.ScientificName.Contains(text) ||
                                         f.Names.Any(n => n.Name.Contains(text) || n.Transliteration.Contains(folded)));
            }

            if (criteria.CategoryId.HasValue)
            {
                query = query.Where(f => f.FoodCategoryId == criteria.CategoryId.Value);
            }

            if (criteria.Status.HasValue)
            {
                query = query.Where(f => f.Status == criteria.Status.Value);
            }

            switch (criteria.NutritionData)
            {
                case NutritionDataFilter.Verified:
                    query = query.Where(f => f.NutritionProfiles.Any(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified));
                    break;
                case NutritionDataFilter.AwaitingVerification:
                    query = query.Where(f => f.NutritionProfiles.Any(p => p.VerificationStatus == VerificationStatus.Unverified));
                    break;
                case NutritionDataFilter.NoData:
                    query = query.Where(f => !f.NutritionProfiles.Any());
                    break;
            }

            result.TotalCount = await query.CountAsync();
            result.Items = await query
                .OrderBy(f => f.Name)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(f => new AdminFoodListItem
                {
                    Id = f.Id,
                    Name = f.Name,
                    Slug = f.Slug,
                    TeluguName = f.Names.Where(n => n.LanguageId == teluguId).OrderByDescending(n => n.IsPrimary).Select(n => n.Name).FirstOrDefault(),
                    HindiName = f.Names.Where(n => n.LanguageId == hindiId).OrderByDescending(n => n.IsPrimary).Select(n => n.Name).FirstOrDefault(),
                    CategoryName = f.FoodCategory.Name,
                    Status = f.Status,
                    NutritionSourceShortName = f.NutritionProfiles
                        .OrderByDescending(p => p.IsPrimary).ThenBy(p => p.Source.Priority)
                        .Select(p => p.Source.ShortName).FirstOrDefault(),
                    HasVerifiedPrimaryProfile = f.NutritionProfiles.Any(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified),
                    HasUnverifiedProfile = f.NutritionProfiles.Any(p => p.VerificationStatus == VerificationStatus.Unverified),
                    HasAnyProfile = f.NutritionProfiles.Any(),
                    ImageCount = f.Images.Count(),
                    HasPrimaryImage = f.Images.Any(i => i.IsPrimary),
                    PrimaryImagePath = f.Images.Where(i => i.IsPrimary).Select(i => i.FilePath).FirstOrDefault(),
                    IsPubliclyVisible = f.Status == FoodStatus.Published && f.FoodCategory.IsActive &&
                                        f.NutritionProfiles.Any(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified),
                    LastChangedUtc = f.UpdatedAtUtc ?? f.CreatedAtUtc
                })
                .ToListAsync();

            return result;
        }

        // =====================================================================
        // Editor
        // =====================================================================

        public async Task<FoodEditorData> GetEditorAsync(int foodId)
        {
            var data = await Db.Foods.AsNoTracking().Where(f => f.Id == foodId).Select(f => new FoodEditorData
            {
                Id = f.Id,
                Name = f.Name,
                Slug = f.Slug,
                ScientificName = f.ScientificName,
                Description = f.Description,
                CategoryId = f.FoodCategoryId,
                CategoryName = f.FoodCategory.Name,
                CategoryImageFolder = f.FoodCategory.ImageFolder,
                Status = f.Status,
                RowVersion = f.RowVersion,
                CreatedAtUtc = f.CreatedAtUtc,
                UpdatedAtUtc = f.UpdatedAtUtc
            }).SingleOrDefaultAsync();

            if (data == null)
            {
                return null;
            }

            var names = await Db.FoodNames.AsNoTracking().Where(n => n.FoodId == foodId)
                .OrderBy(n => n.Language.SortOrder).ThenByDescending(n => n.IsPrimary).ThenBy(n => n.Name)
                .Select(n => new FoodNameRow
                {
                    Id = n.Id,
                    LanguageId = n.LanguageId,
                    LanguageCode = n.Language.Code,
                    LanguageName = n.Language.Name,
                    NativeLanguageName = n.Language.NativeName,
                    Name = n.Name,
                    Transliteration = n.Transliteration,
                    IsPrimary = n.IsPrimary,
                    RowVersion = n.RowVersion
                }).ToListAsync();
            foreach (var n in names)
            {
                n.IsMainName = n.IsPrimary && n.LanguageCode == Language.EnglishCode;
            }

            data.Names = names;
            data.TeluguName = names.Where(n => n.LanguageCode == Language.TeluguCode).Select(n => n.Name).FirstOrDefault();
            data.HindiName = names.Where(n => n.LanguageCode == Language.HindiCode).Select(n => n.Name).FirstOrDefault();

            data.Varieties = await Db.FoodVarieties.AsNoTracking().Where(v => v.FoodId == foodId)
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Name)
                .Select(v => new FoodVarietyRow
                {
                    Id = v.Id,
                    Name = v.Name,
                    Description = v.Description,
                    SortOrder = v.SortOrder,
                    ProfileCount = Db.NutritionProfiles.Count(p => p.FoodVarietyId == v.Id),
                    RowVersion = v.RowVersion
                }).ToListAsync();

            data.Images = await Db.FoodImages.AsNoTracking().Where(i => i.FoodId == foodId)
                .OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).ThenBy(i => i.Id)
                .Select(i => new FoodImageRow
                {
                    Id = i.Id,
                    FilePath = i.FilePath,
                    ContentType = i.ContentType,
                    FileSizeBytes = i.FileSizeBytes,
                    AltText = i.AltText,
                    Credit = i.Credit,
                    License = i.License,
                    SourceUrl = i.SourceUrl,
                    IsPrimary = i.IsPrimary,
                    SortOrder = i.SortOrder,
                    RowVersion = i.RowVersion
                }).ToListAsync();

            data.Languages = await Db.Languages.AsNoTracking().Where(l => l.IsActive)
                .OrderBy(l => l.SortOrder).ThenBy(l => l.Name)
                .Select(l => new LanguageOption { Id = l.Id, Code = l.Code, Name = l.Name, NativeName = l.NativeName })
                .ToListAsync();

            data.NutritionProfiles = await Db.NutritionProfiles.AsNoTracking().Where(p => p.FoodId == foodId)
                .OrderByDescending(p => p.IsPrimary).ThenByDescending(p => p.UpdatedAtUtc ?? p.CreatedAtUtc)
                .Select(p => new NutritionProfileRow
                {
                    Id = p.Id,
                    SourceId = p.SourceId,
                    SourceShortName = p.Source.ShortName,
                    SourceReference = p.SourceReference,
                    FoodVarietyId = p.FoodVarietyId,
                    VarietyName = p.FoodVariety.Name,
                    PreparationState = p.PreparationState,
                    VerificationStatus = p.VerificationStatus,
                    IsPrimary = p.IsPrimary,
                    Notes = p.Notes,
                    ValueCount = p.Values.Count(),
                    CreatedByUserId = p.CreatedByUserId,
                    UpdatedByUserId = p.UpdatedByUserId,
                    CreatedAtUtc = p.CreatedAtUtc,
                    UpdatedAtUtc = p.UpdatedAtUtc,
                    VerifiedByUserId = p.VerifiedByUserId,
                    VerifiedAtUtc = p.VerifiedAtUtc,
                    RowVersion = p.RowVersion
                }).ToListAsync();

            var healthNotes = await Db.FoodHealthNotes.AsNoTracking().Where(n => n.FoodId == foodId)
                .OrderBy(n => n.NoteType).ThenBy(n => n.SortOrder).ThenBy(n => n.Id)
                .Select(n => new FoodHealthNoteRow
                {
                    Id = n.Id,
                    NoteType = n.NoteType,
                    LanguageId = n.LanguageId,
                    LanguageName = n.Language.Name,
                    Title = n.Title,
                    Body = n.Body,
                    SourceId = n.SourceId,
                    SourceShortName = n.Source.ShortName,
                    SourceTitle = n.Source.Title,
                    SourceDetail = n.SourceDetail,
                    VerificationStatus = n.VerificationStatus,
                    CreatedByUserId = n.CreatedByUserId,
                    UpdatedByUserId = n.UpdatedByUserId,
                    CreatedAtUtc = n.CreatedAtUtc,
                    UpdatedAtUtc = n.UpdatedAtUtc,
                    VerifiedAtUtc = n.VerifiedAtUtc,
                    SortOrder = n.SortOrder
                }).ToListAsync();

            var noteUserIds = healthNotes.SelectMany(n => new[] { n.CreatedByUserId, n.UpdatedByUserId })
                .Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            var noteUsers = await Db.Users.AsNoTracking().Where(u => noteUserIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FirstName, u.LastName, u.UserName }).ToListAsync();
            var noteUserNames = noteUsers.ToDictionary(u => u.Id,
                u => string.IsNullOrWhiteSpace((u.FirstName + " " + u.LastName).Trim()) ? u.UserName : (u.FirstName + " " + u.LastName).Trim());
            foreach (var item in healthNotes)
            {
                item.CreatedByDisplayName = item.CreatedByUserId != null && noteUserNames.ContainsKey(item.CreatedByUserId)
                    ? noteUserNames[item.CreatedByUserId] : "Former account";
                item.UpdatedByDisplayName = item.UpdatedByUserId != null && noteUserNames.ContainsKey(item.UpdatedByUserId)
                    ? noteUserNames[item.UpdatedByUserId] : item.CreatedByDisplayName;
            }

            var rejectionAudit = await Db.FoodAuditLog.AsNoTracking()
                .Where(a => a.FoodId == foodId && a.Action == FoodAuditAction.HealthNoteRejected)
                .OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id)
                .Select(a => new { a.UserDisplayName, a.OccurredAtUtc, a.Details })
                .ToListAsync();
            var allRejections = new List<FoodHealthNoteAuditRow>();
            foreach (var rejection in rejectionAudit)
            {
                var noteId = TryGetRejectedHealthNoteId(rejection.Details, out var reason);
                if (noteId > 0)
                {
                    allRejections.Add(new FoodHealthNoteAuditRow
                    {
                        HealthNoteId = noteId,
                        UserDisplayName = rejection.UserDisplayName,
                        OccurredAtUtc = rejection.OccurredAtUtc,
                        Reason = reason
                    });
                }

                var item = healthNotes.SingleOrDefault(n => n.Id == noteId);
                if (item != null)
                {
                    var previous = item.Rejections.ToList();
                    previous.Add(allRejections[allRejections.Count - 1]);
                    item.Rejections = previous;
                }
            }
            data.HealthNotes = healthNotes;
            data.HealthNoteRejections = allRejections;

            data.References = await Db.FoodReferences.AsNoTracking().Where(r => r.FoodId == foodId)
                .OrderBy(r => r.SortOrder).ThenBy(r => r.Source.ShortName)
                .Select(r => new FoodReferenceRow
                {
                    FoodId = r.FoodId,
                    FoodName = r.Food.Name,
                    SourceId = r.SourceId,
                    SourceShortName = r.Source.ShortName,
                    SourceTitle = r.Source.Title,
                    Note = r.Note,
                    SortOrder = r.SortOrder,
                    CreatedAtUtc = r.CreatedAtUtc,
                    NutritionProfileCount = Db.NutritionProfiles.Count(p => p.FoodId == r.FoodId && p.SourceId == r.SourceId),
                    HealthNoteCount = Db.FoodHealthNotes.Count(n => n.FoodId == r.FoodId && n.SourceId == r.SourceId),
                    IsLastPublishedReference = r.Food.Status == FoodStatus.Published && r.Food.References.Count() <= 1
                }).ToListAsync();

            data.Sources = await Db.Sources.AsNoTracking().Where(s => s.IsActive)
                .OrderBy(s => s.Priority).ThenBy(s => s.ShortName)
                .Select(s => new SourceOption { Id = s.Id, ShortName = s.ShortName, Title = s.Title, Priority = s.Priority, IsActive = s.IsActive })
                .ToListAsync();

            data.Checklist = await GetPublishChecklistAsync(foodId);

            data.RecentChanges = await Db.FoodAuditLog.AsNoTracking().Where(a => a.FoodId == foodId)
                .OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id)
                .Take(8)
                .Select(a => new FoodAuditRow
                {
                    Action = a.Action,
                    Details = a.Details,
                    UserDisplayName = a.UserDisplayName,
                    OccurredAtUtc = a.OccurredAtUtc
                }).ToListAsync();

            return data;
        }

        private static int TryGetRejectedHealthNoteId(string details, out string reason)
        {
            reason = null;
            const string prefix = "health-note:";
            const string reasonMarker = "|reason:";
            if (string.IsNullOrEmpty(details) || !details.StartsWith(prefix, StringComparison.Ordinal))
            {
                return 0;
            }

            var marker = details.IndexOf(reasonMarker, prefix.Length, StringComparison.Ordinal);
            if (marker < 0 || !int.TryParse(details.Substring(prefix.Length, marker - prefix.Length), out var id))
            {
                return 0;
            }

            reason = details.Substring(marker + reasonMarker.Length);
            return id;
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private Task<FoodPublishingSnapshot> LoadSnapshotAsync(int foodId)
        {
            return Db.Foods.AsNoTracking().Where(f => f.Id == foodId).Select(f => new FoodPublishingSnapshot
            {
                Status = f.Status,
                CategoryActive = f.FoodCategory.IsActive,
                HasEnglishName = f.Names.Any(n => n.Language.Code == Language.EnglishCode),
                HasTeluguName = f.Names.Any(n => n.Language.Code == Language.TeluguCode),
                HasHindiName = f.Names.Any(n => n.Language.Code == Language.HindiCode),
                HasDescription = f.Description != null && f.Description.Trim() != string.Empty,
                HasCreditedPrimaryImage = f.Images.Any(i => i.IsPrimary &&
                    i.AltText != null && i.AltText.Trim() != string.Empty &&
                    i.Credit != null && i.Credit.Trim() != string.Empty &&
                    i.License != null && i.License.Trim() != string.Empty),
                HasVerifiedPrimaryProfile = f.NutritionProfiles.Any(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified),
                ReferenceCount = f.References.Count(),
                UncitedHealthNotes = f.HealthNotes.Count(n => n.SourceId == null)
            }).SingleOrDefaultAsync();
        }

        private async Task<OperationResult> CheckNoteReviewAsync(FoodHealthNote note, Actor actor, string verb)
        {
            if (note == null)
            {
                return HealthNoteVerificationRules.Check(null, actor, verb, null);
            }

            // Older FoodAuditLog rows do not carry a health-note ID. Restrict review to users
            // who contributed to any health note on this food, safely including every historical
            // contributor without guessing which similarly titled note was changed.
            var historicalContributors = await Db.FoodAuditLog.AsNoTracking()
                .Where(a => a.FoodId == note.FoodId &&
                            (a.Action == FoodAuditAction.HealthNoteAdded || a.Action == FoodAuditAction.HealthNoteUpdated))
                .Select(a => a.UserId)
                .Distinct()
                .ToListAsync();
            return HealthNoteVerificationRules.Check(note, actor, verb, historicalContributors);
        }

        private async Task<string> UniqueSlugAsync(string name, int? excludeFoodId)
        {
            var baseSlug = SlugGenerator.Generate(name);
            var exclude = excludeFoodId ?? 0;
            var candidate = baseSlug;
            var number = 2;
            while (await Db.Foods.AnyAsync(f => f.Slug == candidate && f.Id != exclude))
            {
                candidate = SlugGenerator.WithSuffix(baseSlug, number++);
            }

            return candidate;
        }

        private static List<string> ValidateFood(FoodInput input, string name)
        {
            var errors = new List<string>();
            if (input == null)
            {
                errors.Add("Food details are required.");
                return errors;
            }

            if (name == null)
            {
                errors.Add("Food name is required.");
            }
            else if (name.Length > 150)
            {
                errors.Add("Food name can be at most 150 characters.");
            }

            if ((TextNormalizer.Clean(input.ScientificName) ?? string.Empty).Length > 200)
            {
                errors.Add("Scientific name can be at most 200 characters.");
            }

            if ((TextNormalizer.Clean(input.Description) ?? string.Empty).Length > 4000)
            {
                errors.Add("Description can be at most 4000 characters.");
            }

            return errors;
        }

        private static List<string> ValidateName(string name, string transliteration)
        {
            var errors = new List<string>();
            if (name == null)
            {
                errors.Add("Name is required.");
            }
            else if (name.Length > 200)
            {
                errors.Add("Name can be at most 200 characters.");
            }

            if (transliteration != null && transliteration.Length > 200)
            {
                errors.Add("Transliteration can be at most 200 characters.");
            }

            return errors;
        }

        private static List<string> ValidateVariety(string name, string description)
        {
            var errors = new List<string>();
            if (name == null)
            {
                errors.Add("Variety name is required.");
            }
            else if (name.Length > 150)
            {
                errors.Add("Variety name can be at most 150 characters.");
            }

            if ((TextNormalizer.Clean(description) ?? string.Empty).Length > 1000)
            {
                errors.Add("Variety description can be at most 1000 characters.");
            }

            return errors;
        }

        private async Task<List<string>> ValidateHealthNoteAsync(HealthNoteInput input)
        {
            var errors = new List<string>();
            if (input == null)
            {
                errors.Add("Note details are required.");
                return errors;
            }

            if (!Enum.IsDefined(typeof(HealthNoteType), input.NoteType))
            {
                errors.Add("Choose benefit, precaution or protein information.");
            }

            var title = TextNormalizer.Clean(input.Title);
            if (title == null || title.Length > 200)
            {
                errors.Add("A title of up to 200 characters is required.");
            }

            if (string.IsNullOrWhiteSpace(input.Body) || input.Body.Trim().Length > 4000)
            {
                errors.Add("Text of up to 4000 characters is required.");
            }

            if ((TextNormalizer.Clean(input.SourceDetail) ?? string.Empty).Length > 300)
            {
                errors.Add("Source detail can be at most 300 characters.");
            }

            if (!await Db.Languages.AnyAsync(l => l.Id == input.LanguageId && l.IsActive))
            {
                errors.Add("Choose an active language.");
            }

            if (!input.SourceId.HasValue)
            {
                errors.Add("Choose an active source. Every benefit, precaution and protein information note must cite one.");
            }
            else if (!await Db.Sources.AnyAsync(s => s.Id == input.SourceId.Value && s.IsActive))
            {
                errors.Add("Choose an active source.");
            }

            return errors;
        }
    }
}
