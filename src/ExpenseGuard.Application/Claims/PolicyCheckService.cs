using ExpenseGuard.Application.Abstractions;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Policies;
using Microsoft.EntityFrameworkCore;

namespace ExpenseGuard.Application.Claims;

/// <summary>Loads what the policy evaluator needs for a claim and runs it.</summary>
public sealed class PolicyCheckService(IAppDbContext db, TimeProvider timeProvider, ExpensePolicyEvaluator evaluator)
{
    /// <summary>Statuses whose lines count towards an employee's daily limits.</summary>
    public static readonly ClaimStatus[] CountedStatuses = [ClaimStatus.Submitted, ClaimStatus.Approved, ClaimStatus.Paid];

    public async Task<PolicyCheckResult> CheckAsync(ExpenseClaim claim, CancellationToken cancellationToken)
    {
        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == claim.EmployeeId, cancellationToken);
        var categoryIds = claim.Lines.Select(l => l.CategoryId).Distinct().ToList();
        var dates = claim.Lines.Select(l => l.ExpenseDate).Distinct().ToList();

        var categories = await db.Categories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToListAsync(cancellationToken);

        var priorSpend = await db.Claims
            .AsNoTracking()
            .Where(c => c.EmployeeId == claim.EmployeeId && c.Id != claim.Id && CountedStatuses.Contains(c.Status))
            .SelectMany(c => c.Lines)
            .Where(l => dates.Contains(l.ExpenseDate) && categoryIds.Contains(l.CategoryId))
            .Select(l => new { l.CategoryId, l.ExpenseDate, l.Amount })
            .ToListAsync(cancellationToken);

        var input = new PolicyCheckInput(
            employee.IsActive,
            timeProvider.Today(),
            claim.Lines.Select(l => new PolicyLine(l.Id, l.CategoryId, l.ExpenseDate, l.Amount, l.HasReceipt)).ToList(),
            categories.ToDictionary(c => c.Id, c => new PolicyCategory(c.Id, c.Name, c.IsActive, c.Policy)),
            priorSpend.Select(p => new PriorSpend(p.CategoryId, p.ExpenseDate, p.Amount)).ToList());

        return evaluator.Evaluate(input);
    }
}
