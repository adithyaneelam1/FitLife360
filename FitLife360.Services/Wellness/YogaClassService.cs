using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Wellness;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;
using FitLife360.Core.Security;
using FitLife360.Core.Wellness;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Fitness;

namespace FitLife360.Services.Wellness
{
    /// <summary>
    /// Yoga classes and bookings. Instructors are approved trainers and manage their own classes; Admins
    /// can manage every class. Once people have booked, the time and place are fixed: the site sends no
    /// notifications, so the instructor cancels the class (with a reason) instead of moving it.
    /// </summary>
    public class YogaClassService : FitnessServiceBase
    {
        public YogaClassService(FitLife360DbContext db)
            : base(db)
        {
        }

        /// <summary>The single definition of a public class: published, by an approved instructor.</summary>
        private IQueryable<YogaClass> PublicClasses()
        {
            return Db.YogaClasses.AsNoTracking().Where(c => c.Status == YogaClassStatus.Published && c.Trainer.Status == ListingStatus.Approved);
        }

        private static IQueryable<YogaClassRow> Rows(IQueryable<YogaClass> classes)
        {
            return classes.Select(c => new YogaClassRow
            {
                Class = c,
                Instructor = c.Trainer,
                Booked = c.Bookings.Count(b => b.Status == YogaBookingStatus.Booked)
            });
        }

        // ------------------------------------------------------------------ public

        /// <summary>Classes that have not started yet, soonest first.</summary>
        public Task<PagedResult<YogaClassRow>> SearchPublicAsync(YogaClassCriteria criteria)
        {
            var now = DateTime.UtcNow;
            var query = PublicClasses().Where(c => c.StartsAtUtc > now);
            var text = TextNormalizer.Truncate(TextNormalizer.Clean(criteria.Query), 100);
            if (text != null)
            {
                query = query.Where(c => c.Title.Contains(text) || c.Trainer.DisplayName.Contains(text) || c.Location.Contains(text));
            }

            if (!string.IsNullOrWhiteSpace(criteria.Instructor))
            {
                query = query.Where(c => c.Trainer.Slug == criteria.Instructor);
            }

            if (criteria.Style.HasValue)
            {
                query = query.Where(c => c.Style == criteria.Style);
            }

            if (criteria.Difficulty.HasValue)
            {
                query = query.Where(c => c.Difficulty == criteria.Difficulty);
            }

            if (criteria.Online.HasValue)
            {
                query = query.Where(c => c.IsOnline == criteria.Online);
            }

            return PageAsync(Rows(query).OrderBy(r => r.Class.StartsAtUtc).ThenBy(r => r.Class.Id), criteria.Page);
        }

        /// <summary>Null when the class does not exist or is not public. The meeting link is removed.</summary>
        public async Task<YogaClassDetails> GetPublicAsync(string slug, Actor viewer)
        {
            var row = await Rows(PublicClasses().Where(c => c.Slug == slug)).SingleOrDefaultAsync();
            if (row == null)
            {
                return null;
            }

            row.Class.MeetingUrl = null;
            var userId = viewer?.UserId;
            return new YogaClassDetails
            {
                Class = row.Class,
                Instructor = row.Instructor,
                Booked = row.Booked,
                IsOwn = userId != null && row.Instructor.UserId == userId,
                IsBooked = userId != null && await Db.YogaBookings.AnyAsync(b => b.YogaClassId == row.Class.Id && b.MemberUserId == userId && b.Status == YogaBookingStatus.Booked)
            };
        }

        /// <summary>Approved trainers who teach at least one upcoming public class.</summary>
        public Task<PagedResult<InstructorRow>> ListInstructorsAsync(string text, int page)
        {
            var now = DateTime.UtcNow;
            var upcoming = PublicClasses().Where(c => c.StartsAtUtc > now);
            var trainers = Db.Trainers.AsNoTracking().Where(t => t.Status == ListingStatus.Approved && upcoming.Any(c => c.TrainerId == t.Id));
            text = TextNormalizer.Truncate(TextNormalizer.Clean(text), 100);
            if (text != null)
            {
                trainers = trainers.Where(t => t.DisplayName.Contains(text) || t.Specialties.Contains(text) || t.City.Contains(text));
            }

            return PageAsync(trainers.Select(t => new InstructorRow { Trainer = t, UpcomingClasses = upcoming.Count(c => c.TrainerId == t.Id) })
                .OrderBy(r => r.Trainer.DisplayName).ThenBy(r => r.Trainer.Id), page);
        }

        // ------------------------------------------------------------------ management

        /// <summary>Only approved trainers teach classes.</summary>
        public Task<bool> CanCreateAsync(Actor actor)
        {
            var userId = actor?.UserId;
            return Db.Trainers.AnyAsync(t => t.UserId == userId && t.Status == ListingStatus.Approved);
        }

        /// <summary>Newest first, so upcoming classes are at the top.</summary>
        public Task<PagedResult<YogaClassRow>> ListManageableAsync(Actor actor, int page)
        {
            return PageAsync(Rows(Manageable(actor).AsNoTracking()).OrderByDescending(r => r.Class.StartsAtUtc).ThenBy(r => r.Class.Id), page);
        }

        /// <summary>Null when the class does not exist or the actor may not manage it.</summary>
        public Task<YogaClass> GetManageableAsync(int id, Actor actor)
        {
            return Manageable(actor).AsNoTracking().Include(c => c.Trainer).SingleOrDefaultAsync(c => c.Id == id);
        }

        /// <summary>People with a current booking; empty unless the actor may manage the class.</summary>
        public async Task<IReadOnlyList<ParticipantRow>> GetParticipantsAsync(int id, Actor actor)
        {
            return await (from c in Manageable(actor)
                          where c.Id == id
                          from b in c.Bookings
                          where b.Status == YogaBookingStatus.Booked
                          join u in Db.Users on b.MemberUserId equals u.Id into users
                          from u in users.DefaultIfEmpty()
                          orderby b.Id
                          select new ParticipantRow
                          {
                              Name = u == null ? "Deleted account" : u.FirstName + " " + u.LastName,
                              Email = u == null ? null : u.Email,
                              AgreedPrice = b.AgreedPrice
                          }).ToListAsync();
        }

        public async Task<OperationResult<int>> CreateAsync(YogaClassInput input, Actor actor)
        {
            var userId = actor?.UserId;
            var trainerId = await Db.Trainers.Where(t => t.UserId == userId && t.Status == ListingStatus.Approved).Select(t => (int?)t.Id).SingleOrDefaultAsync();
            if (trainerId == null)
            {
                return OperationResult<int>.Forbidden("Only approved trainers can create yoga classes.");
            }

            var errors = await CheckClassAsync(input, trainerId.Value, null);
            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var yogaClass = new YogaClass
            {
                TrainerId = trainerId.Value,
                CreatedByUserId = actor.UserId,
                Slug = await UniqueSlugAsync(input.Title + " " + input.StartsAt.Value.ToString("yyyy-MM-dd"), Db.YogaClasses.Select(c => c.Slug))
            };
            Apply(yogaClass, input, actor);
            Db.YogaClasses.Add(yogaClass);
            var saved = await SaveChangesAsync();
            return saved.Succeeded ? OperationResult<int>.Success(yogaClass.Id) : OperationResult<int>.From(saved);
        }

        public Task<OperationResult> UpdateAsync(int id, YogaClassInput input, Actor actor)
        {
            return ChangeAsync(id, input?.RowVersion, actor, async (yogaClass, booked) =>
            {
                var errors = await CheckClassAsync(input, yogaClass.TrainerId, yogaClass);
                if (errors.Count > 0)
                {
                    return OperationResult.Invalid(errors);
                }

                if (booked > 0)
                {
                    if (YogaRules.ToUtc(input.StartsAt.Value) != yogaClass.StartsAtUtc || input.DurationMinutes != yogaClass.DurationMinutes ||
                        input.IsOnline != yogaClass.IsOnline || (!input.IsOnline && TextNormalizer.Clean(input.Location) != yogaClass.Location))
                    {
                        return OperationResult.Conflict("People have booked this class, so its time and place cannot change. Cancel it and create a new one.");
                    }

                    if (input.Capacity < booked)
                    {
                        return OperationResult.Invalid("Places cannot be fewer than the " + booked + " already booked.");
                    }
                }

                Apply(yogaClass, input, actor);
                return await SaveChangesAsync();
            });
        }

        public Task<OperationResult> SetPublishedAsync(int id, bool published, string rowVersion, Actor actor)
        {
            return ChangeAsync(id, rowVersion, actor, async (yogaClass, booked) =>
            {
                if (!published && booked > 0)
                {
                    return OperationResult.Conflict("People have booked this class. Cancel it instead.");
                }

                var startError = published ? YogaRules.StartError(yogaClass.StartsAtUtc, DateTime.UtcNow) : null;
                if (startError != null)
                {
                    return OperationResult.Invalid(startError);
                }

                yogaClass.Status = published ? YogaClassStatus.Published : YogaClassStatus.Draft;
                yogaClass.UpdatedByUserId = actor.UserId;
                return await SaveChangesAsync();
            });
        }

        /// <summary>Final. Everyone who booked sees the reason.</summary>
        public Task<OperationResult> CancelAsync(int id, string reason, string rowVersion, Actor actor)
        {
            return ChangeAsync(id, rowVersion, actor, async (yogaClass, booked) =>
            {
                reason = TextNormalizer.Clean(reason);
                if (reason == null || reason.Length > 500)
                {
                    return OperationResult.Invalid("Give a reason of up to 500 characters.");
                }

                yogaClass.Status = YogaClassStatus.Cancelled;
                yogaClass.CancelReason = reason;
                yogaClass.UpdatedByUserId = actor.UserId;
                return await SaveChangesAsync();
            });
        }

        public Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor)
        {
            return ChangeAsync(id, rowVersion, actor, async (yogaClass, booked) =>
            {
                if (await Db.YogaBookings.AnyAsync(b => b.YogaClassId == id))
                {
                    return OperationResult.Conflict("This class has bookings and cannot be deleted. Cancel it instead.");
                }

                Db.YogaClasses.Remove(yogaClass);
                return await SaveChangesAsync();
            });
        }

        // ------------------------------------------------------------------ bookings (members)

        public async Task<IReadOnlyList<YogaBookingRow>> GetMyBookingsAsync(Actor actor)
        {
            var rows = await Db.YogaBookings.AsNoTracking().Where(b => b.MemberUserId == actor.UserId).OrderByDescending(b => b.YogaClass.StartsAtUtc)
                .Select(b => new YogaBookingRow
                {
                    Id = b.Id,
                    ClassTitle = b.YogaClass.Title,
                    InstructorName = b.YogaClass.Trainer.DisplayName,
                    StartsAtUtc = b.YogaClass.StartsAtUtc,
                    DurationMinutes = b.YogaClass.DurationMinutes,
                    IsOnline = b.YogaClass.IsOnline,
                    Location = b.YogaClass.Location,
                    MeetingUrl = b.YogaClass.MeetingUrl,
                    ClassStatus = b.YogaClass.Status,
                    CancelReason = b.YogaClass.CancelReason,
                    Status = b.Status,
                    AgreedPrice = b.AgreedPrice,
                    RowVersion = b.RowVersion
                }).ToListAsync();
            foreach (var row in rows.Where(r => r.Status != YogaBookingStatus.Booked || r.ClassStatus != YogaClassStatus.Published))
            {
                row.MeetingUrl = null;
            }

            return rows;
        }

        /// <param name="classVersion">Row version of the class as shown, so a changed price or time is never booked unseen.</param>
        public async Task<OperationResult> BookAsync(int classId, string classVersion, Actor actor)
        {
            var auth = RequireSignedIn(actor);
            return auth.Succeeded ? await RunLockedAsync(LockName(classId), () => BookLockedAsync(classId, classVersion, actor)) : auth;
        }

        private async Task<OperationResult> BookLockedAsync(int classId, string classVersion, Actor actor)
        {
            var now = DateTime.UtcNow;
            var row = await Rows(PublicClasses().Where(c => c.Id == classId && c.StartsAtUtc > now)).SingleOrDefaultAsync();
            if (row == null)
            {
                return OperationResult.NotFound("This class can no longer be booked.");
            }

            if (row.Instructor.UserId == actor.UserId)
            {
                return OperationResult.Invalid("You teach this class, so you cannot book it.");
            }

            if (Convert.ToBase64String(row.Class.RowVersion) != classVersion)
            {
                return OperationResult.Conflict("This class was just changed. Check its details, then book again.");
            }

            var booking = await Db.YogaBookings.SingleOrDefaultAsync(b => b.YogaClassId == classId && b.MemberUserId == actor.UserId);
            if (booking != null && booking.Status == YogaBookingStatus.Booked)
            {
                return OperationResult.Conflict("You have already booked this class.");
            }

            if (row.PlacesLeft == 0)
            {
                return OperationResult.Conflict("This class is full.");
            }

            if (booking == null)
            {
                booking = new YogaBooking { YogaClassId = classId, MemberUserId = actor.UserId };
                Db.YogaBookings.Add(booking);
            }

            booking.Status = YogaBookingStatus.Booked;
            booking.AgreedPrice = row.Class.Price;
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> CancelBookingAsync(int bookingId, string rowVersion, Actor actor)
        {
            var booking = actor == null ? null : await Db.YogaBookings.Include(b => b.YogaClass).SingleOrDefaultAsync(b => b.Id == bookingId && b.MemberUserId == actor.UserId);
            if (booking == null)
            {
                return OperationResult.NotFound("Booking not found.");
            }

            var version = CheckVersion(booking, booking.RowVersion, rowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            if (booking.Status != YogaBookingStatus.Booked || booking.YogaClass.Status != YogaClassStatus.Published)
            {
                return OperationResult.Conflict("This booking is already cancelled.");
            }

            if (booking.YogaClass.StartsAtUtc <= DateTime.UtcNow)
            {
                return OperationResult.Conflict("The class has already started.");
            }

            booking.Status = YogaBookingStatus.Cancelled;
            return await SaveChangesAsync();
        }

        // ------------------------------------------------------------------

        private static string LockName(int classId) => "fl360-yoga-class-" + classId;

        private IQueryable<YogaClass> Manageable(Actor actor)
        {
            var isAdmin = actor != null && actor.IsAdmin;
            var userId = actor?.UserId;
            return Db.YogaClasses.Where(c => isAdmin || (c.Trainer.UserId == userId && c.Trainer.Status == ListingStatus.Approved));
        }

        /// <summary>
        /// Every change to a class takes the same lock as booking it, so the booked count the change
        /// relies on cannot move. Cancelled and already started classes are final.
        /// </summary>
        private Task<OperationResult> ChangeAsync(int id, string rowVersion, Actor actor, Func<YogaClass, int, Task<OperationResult>> change)
        {
            return RunLockedAsync(LockName(id), async () =>
            {
                var yogaClass = await Manageable(actor).SingleOrDefaultAsync(c => c.Id == id);
                if (yogaClass == null)
                {
                    return OperationResult.NotFound("Class not found.");
                }

                var version = CheckVersion(yogaClass, yogaClass.RowVersion, rowVersion);
                if (!version.Succeeded)
                {
                    return version;
                }

                if (yogaClass.Status == YogaClassStatus.Cancelled)
                {
                    return OperationResult.Conflict("This class was cancelled and cannot be changed.");
                }

                if (yogaClass.Status == YogaClassStatus.Published && yogaClass.StartsAtUtc <= DateTime.UtcNow)
                {
                    return OperationResult.Conflict("This class has already started and cannot be changed.");
                }

                return await change(yogaClass, await Db.YogaBookings.CountAsync(b => b.YogaClassId == id && b.Status == YogaBookingStatus.Booked));
            });
        }

        private async Task<List<string>> CheckClassAsync(YogaClassInput input, int trainerId, YogaClass existing)
        {
            var errors = Check(input);
            if (errors.Count > 0)
            {
                return errors;
            }

            var starts = YogaRules.ToUtc(input.StartsAt.Value);
            var startError = YogaRules.StartError(starts, DateTime.UtcNow);
            if (startError != null)
            {
                errors.Add(startError);
                return errors;
            }

            var ends = starts.AddMinutes(input.DurationMinutes.Value);
            var id = existing?.Id ?? 0;
            if (await Db.YogaClasses.AnyAsync(c => c.TrainerId == trainerId && c.Id != id && c.Status != YogaClassStatus.Cancelled &&
                c.StartsAtUtc < ends && DbFunctions.AddMinutes(c.StartsAtUtc, c.DurationMinutes) > starts))
            {
                errors.Add("You already have another class at this time.");
            }

            return errors;
        }

        private static void Apply(YogaClass yogaClass, YogaClassInput input, Actor actor)
        {
            yogaClass.Title = TextNormalizer.Clean(input.Title);
            yogaClass.Description = CleanText(input.Description);
            yogaClass.Style = input.Style.Value;
            yogaClass.Difficulty = input.Difficulty.Value;
            yogaClass.StartsAtUtc = YogaRules.ToUtc(input.StartsAt.Value);
            yogaClass.DurationMinutes = input.DurationMinutes.Value;
            yogaClass.Capacity = input.Capacity.Value;
            yogaClass.Price = input.Price.Value;
            yogaClass.IsOnline = input.IsOnline;
            yogaClass.Location = input.IsOnline ? null : TextNormalizer.Clean(input.Location);
            yogaClass.MeetingUrl = input.IsOnline ? TextNormalizer.Clean(input.MeetingUrl) : null;
            yogaClass.UpdatedByUserId = actor.UserId;
        }
    }
}
