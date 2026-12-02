namespace ExpenseGuard.Domain.Policies;

public static class ViolationCodes
{
    public const string EmptyClaim = "empty_claim";
    public const string EmployeeInactive = "employee_inactive";
    public const string CategoryInactive = "category_inactive";
    public const string FutureDate = "future_date";
    public const string MaxPerLineExceeded = "max_per_line_exceeded";
    public const string ReceiptMissing = "receipt_missing";
    public const string DailyLimitExceeded = "daily_limit_exceeded";
}

/// <summary>One broken rule. <see cref="LineIds"/> lists the lines involved; it is empty for claim-level rules.</summary>
public sealed record PolicyViolation(
    string Code,
    string Message,
    IReadOnlyList<int> LineIds,
    int? CategoryId = null,
    DateOnly? ExpenseDate = null,
    decimal? Amount = null,
    decimal? Limit = null);
