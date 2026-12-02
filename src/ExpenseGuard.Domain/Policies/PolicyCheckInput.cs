using ExpenseGuard.Domain.Categories;

namespace ExpenseGuard.Domain.Policies;

public sealed record PolicyLine(int LineId, int CategoryId, DateOnly ExpenseDate, decimal Amount, bool HasReceipt);

public sealed record PolicyCategory(int Id, string Name, bool IsActive, ExpensePolicy Policy);

/// <summary>Spending already claimed on other submitted, approved or paid claims of the same employee.</summary>
public sealed record PriorSpend(int CategoryId, DateOnly ExpenseDate, decimal Amount);

public sealed record PolicyCheckInput(
    bool EmployeeIsActive,
    DateOnly Today,
    IReadOnlyList<PolicyLine> Lines,
    IReadOnlyDictionary<int, PolicyCategory> Categories,
    IReadOnlyList<PriorSpend> PriorSpend);

public sealed record PolicyCheckResult(IReadOnlyList<PolicyViolation> Violations)
{
    public static PolicyCheckResult Passed { get; } = new([]);

    public bool HasViolations => Violations.Count > 0;
}
