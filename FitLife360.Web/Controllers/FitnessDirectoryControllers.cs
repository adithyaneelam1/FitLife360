using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Fitness;
using FitLife360.Services.Fitness;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    // The public, read-only fitness pages. The services return only approved or published items,
    // so everything else is a 404 here.

    public class GymsController : AppControllerBase
    {
        // GET: /gyms?q=&city=&page=
        public async Task<ActionResult> Index(string q, string city, int page = 1)
        {
            var gyms = new GymService(Db);
            ViewBag.Title = "Gyms";
            return View(new DirectoryViewModel<GymCard> { Query = q, City = city, Results = await gyms.SearchPublicAsync(q, city, page), Cities = await gyms.GetPublicCitiesAsync() });
        }

        // GET: /gyms/details/iron-house-hyderabad
        public async Task<ActionResult> Details(string id)
        {
            var details = await new GymService(Db).GetPublicAsync(id);
            if (details == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = details.Gym.Name;
            ViewBag.IsOwner = CurrentActor != null && CurrentActor.UserId == details.Gym.OwnerUserId;
            return View(details);
        }
    }

    public class TrainersController : AppControllerBase
    {
        // GET: /trainers?q=&city=&page=
        public async Task<ActionResult> Index(string q, string city, int page = 1)
        {
            var trainers = new TrainerService(Db);
            ViewBag.Title = "Trainers";
            return View(new DirectoryViewModel<Trainer> { Query = q, City = city, Results = await trainers.SearchPublicAsync(q, city, page), Cities = await trainers.GetPublicCitiesAsync() });
        }

        // GET: /trainers/details/asha-rao
        public async Task<ActionResult> Details(string id)
        {
            var details = await new TrainerService(Db).GetPublicAsync(id);
            if (details == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = details.Trainer.DisplayName;
            return View(details);
        }
    }

    public class ExercisesController : AppControllerBase
    {
        // GET: /exercises?query=&muscle=&equipment=&difficulty=&page=
        public async Task<ActionResult> Index(ExerciseCriteria criteria)
        {
            ViewBag.Title = "Exercise library";
            return View(new ExerciseLibraryViewModel { Criteria = criteria, Results = await new ExerciseService(Db).SearchAsync(criteria) });
        }

        // GET: /exercises/details/push-up
        public async Task<ActionResult> Details(string id)
        {
            var exercise = await new ExerciseService(Db).GetPublicAsync(id);
            if (exercise == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = exercise.Name;
            return View(exercise);
        }
    }

    public class WorkoutsController : AppControllerBase
    {
        // GET: /workouts?query=&goal=&difficulty=&page=
        public async Task<ActionResult> Index(WorkoutPlanCriteria criteria)
        {
            ViewBag.Title = "Workout plans";
            return View(new WorkoutLibraryViewModel { Criteria = criteria, Results = await new WorkoutPlanService(Db).SearchPublicAsync(criteria) });
        }

        // GET: /workouts/details/beginner-strength
        public async Task<ActionResult> Details(string id)
        {
            var plan = await new WorkoutPlanService(Db).GetPublicAsync(id);
            if (plan == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = plan.Name;
            return View(plan);
        }
    }
}
