using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Common;
using ExpenseGuard.Domain.Employees;
using ExpenseGuard.Domain.Policies;

namespace ExpenseGuard.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 3, 16, 9, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 3, 16);

    /// <summary>Gives an entity the identity the database would assign.</summary>
    public static T WithId<T>(this T entity, int id)
        where T : Entity
    {
        typeof(Entity).GetProperty(nameof(Entity.Id))!.SetValue(entity, id);
        return entity;
    }

    public static Employee Employee(int id = 1, bool active = true)
    {
        var employee = new Employee($"E{id:000}", $"Employee {id:000}", $"user{id}@example.com", "Department A").WithId(id);
        if (!active)
        {
            employee.Deactivate();
        }

        return employee;
    }

    public static ExpenseCategory Category(
        int id = 1,
        decimal? maxPerLine = null,
        decimal? dailyLimit = null,
        decimal? receiptRequiredAbove = null,
        string code = "MEALS") =>
        new ExpenseCategory(code, $"Category {id}", CategoryKind.Standard, new PolicySettings(maxPerLine, dailyLimit, receiptRequiredAbove, null)).WithId(id);

    public static ExpenseCategory MileageCategory(int id = 2, decimal rate = 0.45m, decimal? maxPerLine = null) =>
        new ExpenseCategory("MILEAGE", "Mileage", CategoryKind.Mileage, new PolicySettings(maxPerLine, null, null, rate)).WithId(id);

    public static ExpenseClaim Claim(Employee? employee = null, int id = 1) =>
        new ExpenseClaim(employee ?? Employee(), "Test claim", Now).WithId(id);

    public static LineDetails Line(decimal? amount = 10m, DateOnly? date = null, bool receipt = true, string description = "Expense") =>
        new(date ?? Today, description, amount, null, receipt);

    public static LineDetails Distance(decimal distanceKm, DateOnly? date = null) =>
        new(date ?? Today, "Trip", null, distanceKm, false);

    /// <summary>A claim with one line per amount, lines numbered from 1.</summary>
    public static ExpenseClaim ClaimWithLines(ExpenseCategory category, params decimal[] amounts)
    {
        var claim = Claim();
        for (var i = 0; i < amounts.Length; i++)
        {
            claim.AddLine(category, Line(amounts[i]), Now).WithId(i + 1);
        }

        return claim;
    }

    public static ExpenseClaim SubmittedClaim()
    {
        var claim = ClaimWithLines(Category(), 25m);
        claim.Submit(PolicyCheckResult.Passed, Now);
        claim.ClearDomainEvents();
        return claim;
    }

    public static ExpenseClaim ApprovedClaim()
    {
        var claim = SubmittedClaim();
        claim.Approve("approver1", null, Now);
        claim.ClearDomainEvents();
        return claim;
    }
}
