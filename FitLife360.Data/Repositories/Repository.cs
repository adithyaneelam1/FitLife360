using System;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Entities;
using FitLife360.Core.Interfaces;

namespace FitLife360.Data.Repositories
{
    public class Repository<TEntity> : IRepository<TEntity> where TEntity : BaseEntity
    {
        private readonly FitLife360DbContext _context;
        private readonly DbSet<TEntity> _set;

        public Repository(FitLife360DbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _set = context.Set<TEntity>();
        }

        public Task<TEntity> GetByIdAsync(int id)
        {
            return _set.FindAsync(id);
        }

        public IQueryable<TEntity> Query()
        {
            return _set;
        }

        public IQueryable<TEntity> QueryNoTracking()
        {
            return _set.AsNoTracking();
        }

        public void Add(TEntity entity)
        {
            _set.Add(entity);
        }

        public void Update(TEntity entity)
        {
            if (_context.Entry(entity).State == EntityState.Detached)
            {
                _set.Attach(entity);
            }

            _context.Entry(entity).State = EntityState.Modified;
        }

        public void Remove(TEntity entity)
        {
            _set.Remove(entity);
        }
    }
}
