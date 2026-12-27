using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Entities;

namespace FitLife360.Core.Interfaces
{
    public interface IRepository<TEntity> where TEntity : BaseEntity
    {
        Task<TEntity> GetByIdAsync(int id);

        /// <summary>Tracked query for read/write scenarios.</summary>
        IQueryable<TEntity> Query();

        /// <summary>Untracked query for read-only scenarios (lists, reports).</summary>
        IQueryable<TEntity> QueryNoTracking();

        void Add(TEntity entity);

        void Update(TEntity entity);

        void Remove(TEntity entity);
    }
}
