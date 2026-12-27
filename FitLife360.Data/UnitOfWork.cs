using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FitLife360.Core.Entities;
using FitLife360.Core.Interfaces;
using FitLife360.Data.Repositories;

namespace FitLife360.Data
{
    public class UnitOfWork : IUnitOfWork
    {
        private readonly FitLife360DbContext _context;
        private readonly Dictionary<Type, object> _repositories = new Dictionary<Type, object>();
        private bool _disposed;

        public UnitOfWork(FitLife360DbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public IRepository<TEntity> Repository<TEntity>() where TEntity : BaseEntity
        {
            if (!_repositories.TryGetValue(typeof(TEntity), out var repository))
            {
                repository = new Repository<TEntity>(_context);
                _repositories[typeof(TEntity)] = repository;
            }

            return (IRepository<TEntity>)repository;
        }

        public Task<int> SaveChangesAsync()
        {
            return _context.SaveChangesAsync();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _context.Dispose();
            _disposed = true;
            GC.SuppressFinalize(this);
        }
    }
}
