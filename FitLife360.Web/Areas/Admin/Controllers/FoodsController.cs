using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Hosting;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Services.Foods;
using FitLife360.Services.Media;
using FitLife360.Services.Nutrition;
using FitLife360.Services.Reference;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Food management (Phase 2, Step 4): list, add, and the food editor (Overview, Names &amp;
    /// translations, Varieties, Images). Admins and Food Editors edit; only Admins archive (delete)
    /// and restore. Every rule is enforced in the services; this controller only maps HTTP.
    /// </summary>
    [FitLifeAuthorize(Roles = RoleNames.AdminOrFoodEditor)]
    public class FoodsController : AdminControllerBase
    {
        private const int PageSize = 25;

        private IFoodImageStorage Storage => new FileSystemFoodImageStorage(HostingEnvironment.MapPath("~/"));

        private IFoodService Foods => new FoodService(Db, Storage);

        private IFoodImageService ImageService => new FoodImageService(Db, Storage);

        private ICategoryService Categories => new CategoryService(Db);

        private bool IsAdmin => User.IsInRole(RoleNames.Admin);

        // =====================================================================
        // List & add
        // =====================================================================

        // GET: /admin/foods?q=&categoryId=&status=&nutrition=&page=
        public async Task<ActionResult> Index(string q, int? categoryId, FoodStatus? status, NutritionDataFilter nutrition = NutritionDataFilter.Any, int page = 1)
        {
            page = Math.Max(1, page);
            var list = await Foods.GetAdminListAsync(new AdminFoodListCriteria
            {
                Query = q,
                CategoryId = categoryId,
                Status = status,
                NutritionData = nutrition,
                Page = page,
                PageSize = PageSize
            });

            ViewBag.Title = "Foods";
            return View(new FoodsIndexViewModel
            {
                Query = q,
                CategoryId = categoryId,
                Status = status,
                Nutrition = nutrition,
                Page = page,
                PageSize = PageSize,
                List = list,
                Categories = await Categories.ListAsync(includeInactive: true)
            });
        }

        // GET: /admin/foods/create
        public async Task<ActionResult> Create()
        {
            ViewBag.Title = "Add food";
            ViewBag.Categories = await Categories.ListAsync(includeInactive: false);
            return View(new FoodFormViewModel());
        }

        // POST: /admin/foods/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create(FoodFormViewModel model)
        {
            ViewBag.Title = "Add food";
            if (ModelState.IsValid)
            {
                var result = await Foods.CreateAsync(model.ToInput(), CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("“" + model.Name.Trim() + "” was created as a draft. Add its Telugu and Hindi names next.");
                    return RedirectToAction("Edit", new { id = result.Value });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, FoodFormViewModel.ErrorFields);
            }

            ViewBag.Categories = await Categories.ListAsync(includeInactive: false);
            return View(model);
        }

        // =====================================================================
        // Overview
        // =====================================================================

        // GET: /admin/foods/edit/5
        public Task<ActionResult> Edit(int id) => EditorAsync(id, FoodEditorTab.Overview);

        // POST: /admin/foods/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Overview")] FoodFormViewModel model)
        {
            var conflict = false;
            if (ModelState.IsValid)
            {
                var result = await Foods.UpdateAsync(id, model.ToInput(), model.RowVersionBytes(), CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Changes saved.");
                    return RedirectToAction("Edit", new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                conflict = result.ErrorKind == OperationErrorKind.Conflict;
                AddErrors(result, Prefixed("Overview", FoodFormViewModel.ErrorFields));
            }

            // Re-show what the user typed (with the row version they started from, so a conflict stays a conflict).
            return await EditorAsync(id, FoodEditorTab.Overview, vm =>
            {
                vm.Overview = model;
                vm.ConflictDetected = conflict;
            });
        }

        // POST: /admin/foods/archive/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Archive(int id)
        {
            var result = await Foods.ArchiveAsync(id, CurrentActor);
            return AfterAction(result, id, "Edit", "The food was archived. It is hidden everywhere and can't be edited until it is restored.");
        }

        // POST: /admin/foods/restore/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Restore(int id)
        {
            var result = await Foods.RestoreAsync(id, CurrentActor);
            return AfterAction(result, id, "Edit", "The food was restored as a draft.");
        }

        // =====================================================================
        // Names & translations
        // =====================================================================

        // GET: /admin/foods/names/5?edit=12
        public Task<ActionResult> Names(int id, int? edit) => EditorAsync(id, FoodEditorTab.Names, vm =>
        {
            var row = edit.HasValue ? vm.Data.Names.FirstOrDefault(n => n.Id == edit.Value && !n.IsMainName) : null;
            if (row != null)
            {
                vm.NameForm = FoodNameFormViewModel.From(row);
            }
        });

        // POST: /admin/foods/savename/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SaveName(int id, [Bind(Prefix = "NameForm")] FoodNameFormViewModel model)
        {
            if (ModelState.IsValid)
            {
                OperationResult result;
                if (model.NameId.HasValue)
                {
                    if (!await BelongsToFoodAsync(id, nameId: model.NameId))
                    {
                        return HttpNotFound();
                    }

                    result = await Foods.UpdateNameAsync(model.NameId.Value, model.ToInput(), CurrentActor, model.RowVersionBytes());
                }
                else
                {
                    result = await Foods.AddNameAsync(id, model.ToInput(), CurrentActor);
                }

                if (result.Succeeded)
                {
                    FlashSuccess(model.NameId.HasValue ? "Name saved." : "Name “" + model.Name.Trim() + "” added.");
                    return RedirectToAction("Names", new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, Prefixed("NameForm", FoodNameFormViewModel.ErrorFields));
                return await EditorAsync(id, FoodEditorTab.Names, vm =>
                {
                    vm.NameForm = model;
                    vm.ConflictDetected = result.ErrorKind == OperationErrorKind.Conflict;
                });
            }

            return await EditorAsync(id, FoodEditorTab.Names, vm => vm.NameForm = model);
        }

        // POST: /admin/foods/makeprimaryname/5?nameId=12
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> MakePrimaryName(int id, int nameId)
        {
            var data = await Foods.GetEditorAsync(id);
            var row = data?.Names.FirstOrDefault(n => n.Id == nameId);
            if (row == null)
            {
                return HttpNotFound();
            }

            var result = await Foods.UpdateNameAsync(nameId, new FoodNameInput { LanguageId = row.LanguageId, Name = row.Name, Transliteration = row.Transliteration, IsPrimary = true }, CurrentActor);
            return AfterAction(result, id, "Names", "“" + row.Name + "” is now the primary " + row.LanguageName + " name.");
        }

        // POST: /admin/foods/removename/5?nameId=12
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemoveName(int id, int nameId)
        {
            if (!await BelongsToFoodAsync(id, nameId: nameId))
            {
                return HttpNotFound();
            }

            var result = await Foods.RemoveNameAsync(nameId, CurrentActor);
            return AfterAction(result, id, "Names", "Name removed.");
        }

        // =====================================================================
        // Varieties
        // =====================================================================

        // GET: /admin/foods/varieties/5?edit=3
        public Task<ActionResult> Varieties(int id, int? edit) => EditorAsync(id, FoodEditorTab.Varieties, vm =>
        {
            var row = edit.HasValue ? vm.Data.Varieties.FirstOrDefault(v => v.Id == edit.Value) : null;
            if (row != null)
            {
                vm.VarietyForm = FoodVarietyFormViewModel.From(row);
            }
        });

        // POST: /admin/foods/savevariety/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SaveVariety(int id, [Bind(Prefix = "VarietyForm")] FoodVarietyFormViewModel model)
        {
            if (ModelState.IsValid)
            {
                OperationResult result;
                if (model.VarietyId.HasValue)
                {
                    if (!await BelongsToFoodAsync(id, varietyId: model.VarietyId))
                    {
                        return HttpNotFound();
                    }

                    result = await Foods.UpdateVarietyAsync(model.VarietyId.Value, model.ToInput(), CurrentActor, model.RowVersionBytes());
                }
                else
                {
                    result = await Foods.AddVarietyAsync(id, model.ToInput(), CurrentActor);
                }

                if (result.Succeeded)
                {
                    FlashSuccess(model.VarietyId.HasValue ? "Variety saved." : "Variety “" + model.Name.Trim() + "” added.");
                    return RedirectToAction("Varieties", new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, Prefixed("VarietyForm", FoodVarietyFormViewModel.ErrorFields));
                return await EditorAsync(id, FoodEditorTab.Varieties, vm =>
                {
                    vm.VarietyForm = model;
                    vm.ConflictDetected = result.ErrorKind == OperationErrorKind.Conflict;
                });
            }

            return await EditorAsync(id, FoodEditorTab.Varieties, vm => vm.VarietyForm = model);
        }

        // POST: /admin/foods/removevariety/5?varietyId=3
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemoveVariety(int id, int varietyId)
        {
            if (!await BelongsToFoodAsync(id, varietyId: varietyId))
            {
                return HttpNotFound();
            }

            var result = await Foods.RemoveVarietyAsync(varietyId, CurrentActor);
            return AfterAction(result, id, "Varieties", "Variety removed.");
        }

        // =====================================================================
        // Images
        // =====================================================================

        // GET: /admin/foods/images/5?edit=7
        public Task<ActionResult> Images(int id, int? edit) => EditorAsync(id, FoodEditorTab.Images, vm =>
        {
            var row = edit.HasValue ? vm.Data.Images.FirstOrDefault(i => i.Id == edit.Value) : null;
            if (row != null)
            {
                vm.ImageForm = FoodImageFormViewModel.From(row);
            }
        });

        // POST: /admin/foods/uploadimage/5 (multipart/form-data)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> UploadImage(int id, [Bind(Prefix = "ImageForm")] FoodImageFormViewModel model)
        {
            model.ImageId = null;
            var file = model.Image;
            if (file == null || file.ContentLength == 0)
            {
                ModelState.AddModelError("ImageForm.Image", "Choose an image file to upload.");
            }
            else if (file.ContentLength > FoodImageRules.MaxBytes)
            {
                ModelState.AddModelError("ImageForm.Image", "The image is larger than 2 MB. Choose a smaller file.");
            }

            byte[] content = null;
            if (!ModelState.ContainsKey("ImageForm.Image") || ModelState["ImageForm.Image"].Errors.Count == 0)
            {
                using (var buffer = new MemoryStream(file.ContentLength))
                {
                    await file.InputStream.CopyToAsync(buffer);
                    content = buffer.ToArray();
                }

                if (!ModelState.IsValid)
                {
                    // Other fields are wrong too: report a bad file in the same round.
                    var fileError = FoodImageService.CheckFile(Path.GetFileName(file.FileName ?? string.Empty), content);
                    if (fileError != null)
                    {
                        ModelState.AddModelError("ImageForm.Image", fileError);
                    }
                }
            }

            if (ModelState.IsValid)
            {
                var input = new FoodImageUploadInput
                {
                    Content = content,
                    FileName = Path.GetFileName(file.FileName ?? string.Empty),
                    AltText = model.AltText,
                    Credit = model.Credit,
                    License = model.License,
                    LicenseOther = model.LicenseOther,
                    SourceUrl = model.SourceUrl,
                    MakePrimary = model.MakePrimary
                };

                var result = await ImageService.UploadAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Image uploaded.");
                    return RedirectToAction("Images", new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, Prefixed("ImageForm", FoodImageFormViewModel.ErrorFields));
            }

            return await EditorAsync(id, FoodEditorTab.Images, vm => vm.ImageForm = model);
        }

        // POST: /admin/foods/saveimage/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SaveImage(int id, [Bind(Prefix = "ImageForm")] FoodImageFormViewModel model)
        {
            if (!model.ImageId.HasValue || !await BelongsToFoodAsync(id, imageId: model.ImageId))
            {
                return HttpNotFound();
            }

            if (ModelState.IsValid)
            {
                var result = await ImageService.UpdateDetailsAsync(model.ImageId.Value, model.ToDetails(), CurrentActor, model.RowVersionBytes());
                if (result.Succeeded)
                {
                    FlashSuccess("Image details saved.");
                    return RedirectToAction("Images", new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, Prefixed("ImageForm", FoodImageFormViewModel.ErrorFields));
                return await EditorAsync(id, FoodEditorTab.Images, vm =>
                {
                    vm.ImageForm = model;
                    vm.ConflictDetected = result.ErrorKind == OperationErrorKind.Conflict;
                });
            }

            return await EditorAsync(id, FoodEditorTab.Images, vm => vm.ImageForm = model);
        }

        // POST: /admin/foods/makeprimaryimage/5?imageId=7
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> MakePrimaryImage(int id, int imageId)
        {
            if (!await BelongsToFoodAsync(id, imageId: imageId))
            {
                return HttpNotFound();
            }

            var result = await ImageService.SetPrimaryAsync(imageId, CurrentActor);
            return AfterAction(result, id, "Images", "Primary image changed.");
        }

        // POST: /admin/foods/deleteimage/5?imageId=7
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> DeleteImage(int id, int imageId)
        {
            if (!await BelongsToFoodAsync(id, imageId: imageId))
            {
                return HttpNotFound();
            }

            var result = await ImageService.DeleteAsync(imageId, CurrentActor);
            return AfterAction(result, id, "Images", "Image deleted.");
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private async Task<ActionResult> EditorAsync(int id, FoodEditorTab tab, Action<FoodEditorViewModel> configure = null)
        {
            var data = await Foods.GetEditorAsync(id);
            if (data == null)
            {
                return HttpNotFound();
            }

            var categories = await Categories.ListAsync(includeInactive: true);
            var vm = new FoodEditorViewModel
            {
                Data = data,
                Tab = tab,
                IsAdmin = IsAdmin,
                Categories = categories.Where(c => c.IsActive || c.Id == data.CategoryId).ToList(),
                Overview = FoodFormViewModel.From(data),
                NameForm = new FoodNameFormViewModel(),
                VarietyForm = new FoodVarietyFormViewModel { SortOrder = data.Varieties.Count == 0 ? 1 : data.Varieties.Max(v => v.SortOrder) + 1 },
                ImageForm = new FoodImageFormViewModel { MakePrimary = data.Images.Count == 0 },
                NutritionForm = new NutritionProfileFormViewModel { PreparationState = PreparationState.Raw, FoodStatus = data.Status }
            };
            configure?.Invoke(vm);

            ViewBag.Title = data.Name;
            return View("Editor", vm);
        }

        // =====================================================================
        // Nutrition profiles (Step 5)
        // =====================================================================

        private INutritionProfileService Profiles => new NutritionProfileService(Db);

        // GET: /admin/foods/nutrition/5
        public Task<ActionResult> Nutrition(int id) => EditorAsync(id, FoodEditorTab.Nutrition);

        public Task<ActionResult> Benefits(int id, int? edit) => HealthNotesTab(id, HealthNoteType.Benefit, edit);

        public Task<ActionResult> Precautions(int id, int? edit) => HealthNotesTab(id, HealthNoteType.Precaution, edit);

        public Task<ActionResult> ProteinInformation(int id, int? edit) => HealthNotesTab(id, HealthNoteType.ProteinInformation, edit);

        public Task<ActionResult> References(int id) => EditorAsync(id, FoodEditorTab.References);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SaveHealthNote(int id, HealthNoteType type, [Bind(Prefix = "HealthNoteForm")] HealthNoteFormViewModel model)
        {
            if (!IsHealthNoteType(type))
            {
                return HttpNotFound();
            }

            var data = await Foods.GetEditorAsync(id);
            if (data == null)
            {
                return HttpNotFound();
            }

            if (model.NoteId.HasValue && !data.HealthNotes.Any(n => n.Id == model.NoteId.Value && n.NoteType == type))
            {
                return HttpNotFound();
            }

            if (ModelState.IsValid)
            {
                var input = new HealthNoteInput
                {
                    NoteType = type,
                    LanguageId = model.LanguageId ?? 0,
                    Title = model.Title,
                    Body = model.Body,
                    SourceId = model.SourceId,
                    SourceDetail = model.SourceDetail,
                    SortOrder = model.SortOrder
                };
                OperationResult result = model.NoteId.HasValue
                    ? await Foods.UpdateHealthNoteAsync(model.NoteId.Value, input, CurrentActor)
                    : await Foods.AddHealthNoteAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess(model.NoteId.HasValue
                        ? "Information saved. Its previous verification was cleared and it must be reviewed again."
                        : "Information added and awaiting review by a different Admin.");
                    return RedirectToAction(NoteTabAction(type), new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, new[]
                {
                    new KeyValuePair<string, string>("language", "HealthNoteForm." + nameof(model.LanguageId)),
                    new KeyValuePair<string, string>("source", "HealthNoteForm." + nameof(model.SourceId)),
                    new KeyValuePair<string, string>("title", "HealthNoteForm." + nameof(model.Title)),
                    new KeyValuePair<string, string>("Text", "HealthNoteForm." + nameof(model.Body))
                });
            }

            return await EditorAsync(id, NoteTab(type), vm => vm.HealthNoteForm = model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemoveHealthNote(int id, int noteId, HealthNoteType type)
        {
            if (!IsHealthNoteType(type) || !await BelongsToFoodAsync(id, noteId: noteId, noteType: type))
            {
                return HttpNotFound();
            }

            var result = await Foods.RemoveHealthNoteAsync(noteId, CurrentActor);
            return AfterAction(result, id, NoteTabAction(type), "Information removed.");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> VerifyHealthNote(int id, int noteId, HealthNoteType type)
        {
            if (!IsHealthNoteType(type) || !await BelongsToFoodAsync(id, noteId: noteId, noteType: type))
            {
                return HttpNotFound();
            }

            var result = await Foods.VerifyHealthNoteAsync(noteId, CurrentActor);
            return AfterAction(result, id, NoteTabAction(type), "Information verified.");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> RejectHealthNote(int id, int noteId, HealthNoteType type, string reason)
        {
            if (!IsHealthNoteType(type) || !await BelongsToFoodAsync(id, noteId: noteId, noteType: type))
            {
                return HttpNotFound();
            }

            var result = await Foods.RejectHealthNoteAsync(noteId, reason, CurrentActor);
            return AfterAction(result, id, NoteTabAction(type), "Information rejected. The reason was saved to its audit history.");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> AddReference(int id, [Bind(Prefix = "ReferenceForm")] FoodReferenceFormViewModel model)
        {
            var data = await Foods.GetEditorAsync(id);
            if (data == null)
            {
                return HttpNotFound();
            }

            if (ModelState.IsValid)
            {
                var result = await Foods.AddReferenceAsync(id, model.SourceId ?? 0, model.Note, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Food reference added.");
                    return RedirectToAction("References", new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, new[] { new KeyValuePair<string, string>("source", "ReferenceForm." + nameof(model.SourceId)) });
            }

            return await EditorAsync(id, FoodEditorTab.References, vm => vm.ReferenceForm = model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemoveReference(int id, int sourceId)
        {
            var result = await Foods.RemoveReferenceAsync(id, sourceId, CurrentActor);
            return AfterAction(result, id, "References", "Food reference removed.");
        }

        private async Task<ActionResult> HealthNotesTab(int id, HealthNoteType type, int? edit)
        {
            if (edit == null)
            {
                return await EditorAsync(id, NoteTab(type));
            }

            var data = await Foods.GetEditorAsync(id);
            if (data == null)
            {
                return HttpNotFound();
            }

            var row = data.HealthNotes.SingleOrDefault(n => n.Id == edit.Value && n.NoteType == type);
            if (row == null)
            {
                return HttpNotFound();
            }

            return await EditorAsync(id, NoteTab(type), vm => vm.HealthNoteForm = HealthNoteFormViewModel.From(row));
        }

        private static bool IsHealthNoteType(HealthNoteType type) =>
            type == HealthNoteType.Benefit || type == HealthNoteType.Precaution || type == HealthNoteType.ProteinInformation;

        private static FoodEditorTab NoteTab(HealthNoteType type)
        {
            switch (type)
            {
                case HealthNoteType.Benefit: return FoodEditorTab.Benefits;
                case HealthNoteType.Precaution: return FoodEditorTab.Precautions;
                case HealthNoteType.ProteinInformation: return FoodEditorTab.ProteinInformation;
                default: return FoodEditorTab.Benefits;
            }
        }

        private static string NoteTabAction(HealthNoteType type)
        {
            switch (type)
            {
                case HealthNoteType.Benefit: return "Benefits";
                case HealthNoteType.Precaution: return "Precautions";
                case HealthNoteType.ProteinInformation: return "ProteinInformation";
                default: return "Benefits";
            }
        }

        // GET: /admin/foods/nutritionform/5?profileId=9
        public async Task<ActionResult> NutritionForm(int id, int? profileId)
        {
            var data = await Foods.GetEditorAsync(id);
            if (data == null)
            {
                return HttpNotFound();
            }

            NutritionProfileFormViewModel form;
            if (profileId.HasValue)
            {
                var profile = await Profiles.GetForEditAsync(profileId.Value);
                if (profile == null || profile.FoodId != id)
                {
                    return HttpNotFound();
                }

                form = NutritionProfileFormViewModel.From(profile)
                    .WithNutrients(profile.Nutrients)
                    .WithProfileState(profile.FoodStatus, profile.VerificationStatus, profile.IsPrimary);
            }
            else
            {
                form = new NutritionProfileFormViewModel { FoodStatus = data.Status }
                    .WithNutrients(await LoadNutrientsAsync());
            }

            return View("NutritionForm", new NutritionProfileFormPageViewModel
            {
                FoodId = id,
                FoodName = data.Name,
                IsArchived = data.Status == FoodStatus.Archived,
                Form = form,
                Sources = data.Sources,
                Varieties = data.Varieties
            });
        }

        // POST: /admin/foods/savenutrition/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SaveNutrition(int id, [Bind(Prefix = "Form")] NutritionProfileFormViewModel model)
        {
            var data = await Foods.GetEditorAsync(id);
            if (data == null)
            {
                return HttpNotFound();
            }

            if (model.ProfileId.HasValue && data.NutritionProfiles.All(p => p.Id != model.ProfileId.Value))
            {
                return HttpNotFound();
            }

            if (ModelState.IsValid)
            {
                OperationResult result;
                if (model.ProfileId.HasValue)
                {
                    result = await Profiles.UpdateAsync(model.ProfileId.Value, model.ToInput(), model.RowVersionBytes(), CurrentActor);
                }
                else
                {
                    var created = await Profiles.CreateAsync(id, model.ToInput(), CurrentActor);
                    result = created;
                }

                if (result.Succeeded)
                {
                    FlashSuccess(model.ProfileId.HasValue ? "Nutrition profile saved." : "Nutrition profile added. It waits for a second Admin to verify it.");
                    return RedirectToAction("Nutrition", new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, NutritionProfileFormViewModel.ErrorFields);
            }

            return View("NutritionForm", new NutritionProfileFormPageViewModel
            {
                FoodId = id,
                FoodName = data.Name,
                IsArchived = data.Status == FoodStatus.Archived,
                Form = model.WithNutrients(await LoadNutrientsAsync(model.Values)),
                Sources = data.Sources,
                Varieties = data.Varieties,
                ConflictDetected = ModelState[string.Empty]?.Errors.Count > 0
            });
        }

        // POST: /admin/foods/verifynutrition/5?profileId=9
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> VerifyNutrition(int id, int profileId, string note, string rowVersion)
        {
            if (!await BelongsToFoodAsync(id, profileId: profileId))
            {
                return HttpNotFound();
            }

            var result = await Profiles.VerifyAsync(profileId, RowVersionTokens.FromBase64(rowVersion), note, CurrentActor);
            return AfterAction(result, id, "Nutrition", "Nutrition profile verified. It is now the public profile if no other verified primary exists.");
        }

        // POST: /admin/foods/rejectnutrition/5?profileId=9
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> RejectNutrition(int id, int profileId, string note, string rowVersion)
        {
            if (!await BelongsToFoodAsync(id, profileId: profileId))
            {
                return HttpNotFound();
            }

            var result = await Profiles.RejectAsync(profileId, RowVersionTokens.FromBase64(rowVersion), note, CurrentActor);
            return AfterAction(result, id, "Nutrition", "Nutrition profile rejected. The editor has to correct it before it can be verified.");
        }

        // POST: /admin/foods/primarynutrition/5?profileId=9
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> MakePrimaryNutrition(int id, int profileId)
        {
            if (!await BelongsToFoodAsync(id, profileId: profileId))
            {
                return HttpNotFound();
            }

            var result = await Profiles.SetPrimaryAsync(profileId, CurrentActor);
            return AfterAction(result, id, "Nutrition", "Primary nutrition profile changed.");
        }

        /// <summary>All active nutrients (27 approved) with the amounts already stored for this profile.</summary>
        private async Task<IReadOnlyList<NutrientEntry>> LoadNutrientsAsync(IDictionary<int, decimal?> entered = null)
        {
            var nutrients = await Db.Nutrients.AsNoTracking().Where(n => n.IsActive)
                .OrderBy(n => n.SortOrder).ThenBy(n => n.Name)
                .Select(n => new NutrientEntry
                {
                    NutrientId = n.Id,
                    Code = n.Code,
                    Name = n.Name,
                    Unit = n.Unit,
                    Group = n.Group,
                    IsCore = n.IsCore,
                    SortOrder = n.SortOrder
                }).ToListAsync();

            foreach (var nutrient in nutrients)
            {
                if (entered != null && entered.TryGetValue(nutrient.NutrientId, out var amount))
                {
                    nutrient.Amount = amount;
                }
            }

            return nutrients;
        }

        /// <summary>Guards child ids in posted forms: they must belong to the food in the URL.</summary>
        private async Task<bool> BelongsToFoodAsync(int foodId, int? nameId = null, int? varietyId = null, int? imageId = null, int? profileId = null, int? noteId = null, HealthNoteType? noteType = null)
        {
            var data = await Foods.GetEditorAsync(foodId);
            if (data == null)
            {
                return false;
            }

            return (nameId == null || data.Names.Any(n => n.Id == nameId)) &&
                   (varietyId == null || data.Varieties.Any(v => v.Id == varietyId)) &&
                   (imageId == null || data.Images.Any(i => i.Id == imageId)) &&
                   (profileId == null || data.NutritionProfiles.Any(p => p.Id == profileId)) &&
                   (noteId == null || data.HealthNotes.Any(n => n.Id == noteId && (!noteType.HasValue || n.NoteType == noteType.Value)));
        }

        private ActionResult AfterAction(OperationResult result, int id, string action, string success)
        {
            if (result.Succeeded)
            {
                FlashSuccess(success);
            }
            else
            {
                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                FlashError(string.Join(" ", result.Errors));
            }

            return RedirectToAction(action, new { id });
        }

        private static System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, string>> Prefixed(
            string prefix, System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, string>> fields)
        {
            return fields.Select(f => new System.Collections.Generic.KeyValuePair<string, string>(f.Key, prefix + "." + f.Value));
        }
    }
}
