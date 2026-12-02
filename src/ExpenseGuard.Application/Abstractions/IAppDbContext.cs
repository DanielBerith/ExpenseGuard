using ExpenseGuard.Domain.Auditing;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Employees;
using Microsoft.EntityFrameworkCore;

namespace ExpenseGuard.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Employee> Employees { get; }

    DbSet<ExpenseCategory> Categories { get; }

    DbSet<ExpenseClaim> Claims { get; }

    DbSet<ExpenseLine> ExpenseLines { get; }

    DbSet<AuditEntry> AuditEntries { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
