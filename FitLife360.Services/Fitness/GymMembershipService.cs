using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;

namespace FitLife360.Services.Fitness
{
    /// <summary>
    /// Membership plans (gym owner) and memberships: a member requests a plan, the owner approves it with
    /// a start date or rejects it. The price is fixed when requested; the end date follows from the plan.
    /// </summary>
    public class GymMembershipService : FitnessServiceBase
    {
        public GymMembershipService(FitLife360DbContext db)
            : base(db)
        {
        }

        internal static IQueryable<MembershipRow> Rows(FitLife360DbContext db, IQueryable<GymMembership> memberships)
        {
            return from m in memberships
                   join u in db.Users on m.MemberUserId equals u.Id into users
                   from u in users.DefaultIfEmpty()
                   orderby m.Status == MembershipStatus.Requested ? 0 : 1, m.CreatedAtUtc descending
                   select new MembershipRow
                   {
                       Id = m.Id,
                       GymName = m.Plan.Gym.Name,
                       GymSlug = m.Plan.Gym.Status == ListingStatus.Approved ? m.Plan.Gym.Slug : null,
                       PlanName = m.Plan.Name,
                       DurationMonths = m.Plan.DurationMonths,
                       MemberName = u == null ? "Deleted account" : u.FirstName + " " + u.LastName,
                       MemberEmail = u == null ? null : u.Email,
                       Status = m.Status,
                       RequestedAtUtc = m.CreatedAtUtc,
                       StartsOn = m.StartsOn,
                       EndsOn = m.EndsOn,
                       AgreedPrice = m.AgreedPrice,
                       Note = m.Note,
                       RowVersion = m.RowVersion
                   };
        }

        // ------------------------------------------------------------------ plans (owner)

        /// <summary>Null unless the plan belongs to a gym the actor owns.</summary>
        public Task<GymMembershipPlan> GetOwnPlanAsync(int planId, Actor actor)
        {
            return Db.GymMembershipPlans.Include(p => p.Gym).SingleOrDefaultAsync(p => p.Id == planId && p.Gym.OwnerUserId == actor.UserId);
        }

        public async Task<OperationResult<int>> AddPlanAsync(int gymId, MembershipPlanInput input, Actor actor)
        {
            if (actor == null || !await Db.Gyms.AnyAsync(g => g.Id == gymId && g.OwnerUserId == actor.UserId))
            {
                return OperationResult<int>.NotFound("Gym not found.");
            }

            var errors = await CheckPlanAsync(gymId, 0, input);
            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var plan = new GymMembershipPlan { GymId = gymId };
            Apply(plan, input);
            Db.GymMembershipPlans.Add(plan);
            var saved = await SaveChangesAsync();
            return saved.Succeeded ? OperationResult<int>.Success(plan.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdatePlanAsync(int planId, MembershipPlanInput input, Actor actor)
        {
            var plan = actor == null ? null : await GetOwnPlanAsync(planId, actor);
            if (plan == null)
            {
                return OperationResult.NotFound("Plan not found.");
            }

            var errors = await CheckPlanAsync(plan.GymId, planId, input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var version = CheckVersion(plan, plan.RowVersion, input.RowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            // People already asked for this plan expecting its length; the price is stored per membership.
            if (plan.DurationMonths != input.DurationMonths &&
                await Db.GymMemberships.AnyAsync(m => m.GymMembershipPlanId == planId && m.Status == MembershipStatus.Requested))
            {
                return OperationResult.Conflict("Answer the open requests for this plan before changing its duration.");
            }

            Apply(plan, input);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> SetPlanActiveAsync(int planId, bool active, string rowVersion, Actor actor)
        {
            var plan = actor == null ? null : await GetOwnPlanAsync(planId, actor);
            if (plan == null)
            {
                return OperationResult.NotFound("Plan not found.");
            }

            var version = CheckVersion(plan, plan.RowVersion, rowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            plan.IsActive = active;
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> DeletePlanAsync(int planId, string rowVersion, Actor actor)
        {
            var plan = actor == null ? null : await GetOwnPlanAsync(planId, actor);
            if (plan == null)
            {
                return OperationResult.NotFound("Plan not found.");
            }

            var version = CheckVersion(plan, plan.RowVersion, rowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            if (await Db.GymMemberships.AnyAsync(m => m.GymMembershipPlanId == planId))
            {
                return OperationResult.Conflict("This plan has memberships and cannot be deleted. Hide it instead.");
            }

            Db.GymMembershipPlans.Remove(plan);
            return await SaveChangesAsync();
        }

        // ------------------------------------------------------------------ memberships

        public async Task<IReadOnlyList<MembershipRow>> GetMineAsync(Actor actor)
        {
            return await Rows(Db, Db.GymMemberships.Where(m => m.MemberUserId == actor.UserId)).ToListAsync();
        }

        /// <param name="planVersion">Row version of the plan as shown, so a changed price is never accepted unseen.</param>
        public async Task<OperationResult> RequestAsync(int planId, string planVersion, Actor actor)
        {
            var auth = RequireSignedIn(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            // One request at a time per member, so a double click cannot create two.
            return await RunLockedAsync("fl360-membership-" + actor.UserId, () => RequestLockedAsync(planId, planVersion, actor));
        }

        private async Task<OperationResult> RequestLockedAsync(int planId, string planVersion, Actor actor)
        {
            var plan = await Db.GymMembershipPlans.AsNoTracking().Include(p => p.Gym)
                .SingleOrDefaultAsync(p => p.Id == planId && p.IsActive && p.Gym.Status == ListingStatus.Approved);
            if (plan == null)
            {
                return OperationResult.NotFound("This membership plan is not available.");
            }

            if (plan.Gym.OwnerUserId == actor.UserId)
            {
                return OperationResult.Invalid("You own this gym, so you cannot request a membership.");
            }

            if (Convert.ToBase64String(plan.RowVersion) != planVersion)
            {
                return OperationResult.Conflict("This plan was just changed. Check its price and duration, then request it again.");
            }

            var today = MembershipRules.Today;
            if (await Db.GymMemberships.AnyAsync(m => m.MemberUserId == actor.UserId && m.Plan.GymId == plan.GymId &&
                (m.Status == MembershipStatus.Requested || (m.Status == MembershipStatus.Active && m.EndsOn >= today))))
            {
                return OperationResult.Conflict("You already have an open request or a current membership at this gym.");
            }

            Db.GymMemberships.Add(new GymMembership { GymMembershipPlanId = plan.Id, MemberUserId = actor.UserId, AgreedPrice = plan.Price });
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> ApproveAsync(int membershipId, DateTime? startsOn, string rowVersion, Actor actor)
        {
            var membership = await FindForOwnerAsync(membershipId, actor);
            var error = CheckChange(membership, rowVersion, MembershipStatus.Requested);
            if (error != null)
            {
                return error;
            }

            if (membership.Plan.Gym.Status != ListingStatus.Approved)
            {
                return OperationResult.Conflict("Your gym must be approved before you can accept members.");
            }

            var dateError = MembershipRules.StartDateError(startsOn, MembershipRules.Today);
            if (dateError != null)
            {
                return OperationResult.Invalid(dateError);
            }

            membership.Status = MembershipStatus.Active;
            membership.StartsOn = startsOn.Value.Date;
            membership.EndsOn = MembershipRules.EndDate(startsOn.Value, membership.Plan.DurationMonths);
            return await SaveChangesAsync();
        }

        /// <summary>Owner: rejects an open request, or cancels an active membership. A reason is required.</summary>
        public async Task<OperationResult> EndByOwnerAsync(int membershipId, string note, string rowVersion, Actor actor)
        {
            var membership = await FindForOwnerAsync(membershipId, actor);
            var error = CheckChange(membership, rowVersion, MembershipStatus.Requested, MembershipStatus.Active);
            if (error != null)
            {
                return error;
            }

            note = TextNormalizer.Clean(note);
            if (note == null || note.Length > 500)
            {
                return OperationResult.Invalid("Give the member a reason of up to 500 characters.");
            }

            membership.Status = membership.Status == MembershipStatus.Requested ? MembershipStatus.Rejected : MembershipStatus.Cancelled;
            membership.Note = note;
            return await SaveChangesAsync();
        }

        /// <summary>Member: withdraws their own request before the gym answers.</summary>
        public async Task<OperationResult> WithdrawAsync(int membershipId, string rowVersion, Actor actor)
        {
            var membership = actor == null ? null : await Db.GymMemberships.SingleOrDefaultAsync(m => m.Id == membershipId && m.MemberUserId == actor.UserId);
            var error = CheckChange(membership, rowVersion, MembershipStatus.Requested);
            if (error != null)
            {
                return error;
            }

            membership.Status = MembershipStatus.Cancelled;
            return await SaveChangesAsync();
        }

        // ------------------------------------------------------------------

        private async Task<GymMembership> FindForOwnerAsync(int membershipId, Actor actor)
        {
            return actor == null ? null : await Db.GymMemberships.Include(m => m.Plan.Gym)
                .SingleOrDefaultAsync(m => m.Id == membershipId && m.Plan.Gym.OwnerUserId == actor.UserId);
        }

        private OperationResult CheckChange(GymMembership membership, string rowVersion, params MembershipStatus[] allowed)
        {
            if (membership == null)
            {
                return OperationResult.NotFound("Membership not found.");
            }

            var version = CheckVersion(membership, membership.RowVersion, rowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            return allowed.Contains(membership.Status) ? null : OperationResult.Conflict("This membership has already been answered or ended.");
        }

        private async Task<List<string>> CheckPlanAsync(int gymId, int planId, MembershipPlanInput input)
        {
            var errors = Check(input);
            var name = TextNormalizer.Clean(input?.Name);
            if (errors.Count == 0 && await Db.GymMembershipPlans.AnyAsync(p => p.GymId == gymId && p.Id != planId && p.Name == name))
            {
                errors.Add("This gym already has a plan with this name.");
            }

            return errors;
        }

        private static void Apply(GymMembershipPlan plan, MembershipPlanInput input)
        {
            plan.Name = TextNormalizer.Clean(input.Name);
            plan.Description = CleanText(input.Description);
            plan.DurationMonths = input.DurationMonths.Value;
            plan.Price = input.Price.Value;
        }
    }
}
