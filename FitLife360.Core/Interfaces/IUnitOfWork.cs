using System;
using System.Threading.Tasks;
using FitLife360.Core.Entities;

namespace FitLife360.Core.Interfaces
{
    public interface IUnitOfWork : IDisposable
    {
        IRepository<TEntity> Repository<TEntity>() where TEntity : BaseEntity;

        Task<int> SaveChangesAsync();
    }
}
