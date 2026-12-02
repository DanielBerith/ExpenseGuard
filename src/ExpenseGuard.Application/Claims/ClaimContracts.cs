using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Employees;
using ExpenseGuard.Domain.Policies;

namespace ExpenseGuard.Application.Claims;

public sealed record ClaimSummaryDto(
    int Id,
    int EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string Title,
    ClaimStatus Status,
    decimal Total,
    int LineCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? DecidedAt,
    DateTimeOffset? PaidAt);

public sealed record ExpenseLineDto(
    int Id,
    int CategoryId,
    string CategoryCode,
    string CategoryName,
    DateOnly ExpenseDate,
    string Description,
    decimal Amount,
    decimal? DistanceKm,
    decimal? MileageRatePerKm,
    bool HasReceipt)
{
    public static ExpenseLineDto From(ExpenseLine line, ExpenseCategory category) => new(
        line.Id,
        line.CategoryId,
        category.Code,
        category.Name,
        line.ExpenseDate,
        line.Description,
        line.Amount,
        line.DistanceKm,
        line.MileageRatePerKm,
        line.HasReceipt);
}

public sealed record ClaimDecisionDto(int Level, DecisionOutcome Outcome, string DecidedBy, string? Comment, DateTimeOffset DecidedAt)
{
    public static ClaimDecisionDto From(ClaimDecision decision) =>
        new(decision.Level, decision.Outcome, decision.DecidedBy, decision.Comment, decision.DecidedAt);
}

public sealed record ClaimDetailDto(
    int Id,
    int EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string Title,
    ClaimStatus Status,
    decimal Total,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? DecidedAt,
    DateTimeOffset? PaidAt,
    string? PaymentReference,
    IReadOnlyList<ClaimStatus> AllowedTransitions,
    IReadOnlyList<ExpenseLineDto> Lines,
    IReadOnlyList<ClaimDecisionDto> Decisions)
{
    public static ClaimDetailDto From(ExpenseClaim claim, Employee employee, IReadOnlyDictionary<int, ExpenseCategory> categories) => new(
        claim.Id,
        claim.EmployeeId,
        employee.EmployeeNumber,
        employee.DisplayName,
        claim.Title,
        claim.Status,
        claim.Total,
        claim.CreatedAt,
        claim.UpdatedAt,
        claim.SubmittedAt,
        claim.DecidedAt,
        claim.PaidAt,
        claim.PaymentReference,
        ExpenseClaim.Transitions.AllowedFrom(claim.Status),
        claim.Lines
            .OrderBy(l => l.ExpenseDate)
            .ThenBy(l => l.Id)
            .Select(l => ExpenseLineDto.From(l, categories[l.CategoryId]))
            .ToList(),
        claim.Decisions
            .OrderBy(d => d.DecidedAt)
            .Select(ClaimDecisionDto.From)
            .ToList());
}

public sealed record PolicyCheckDto(int ClaimId, bool Passed, IReadOnlyList<PolicyViolation> Violations);

public sealed record CreateClaimRequest(int? EmployeeId, string? Title);

public sealed record UpdateClaimRequest(string? Title);

public sealed record LineRequest(
    int? CategoryId,
    DateOnly? ExpenseDate,
    string? Description,
    decimal? Amount,
    decimal? DistanceKm,
    bool? HasReceipt)
{
    public LineDetails ToDetails() =>
        new(ExpenseDate!.Value, Description!, Amount, DistanceKm, HasReceipt ?? false);
}

public sealed record ApproveClaimRequest(string? Comment);

public sealed record RejectClaimRequest(string? Reason);

public sealed record PayClaimRequest(string? PaymentReference);

public sealed record ClaimQuery(
    int? EmployeeId = null,
    ClaimStatus? Status = null,
    string? Search = null,
    DateOnly? SubmittedFrom = null,
    DateOnly? SubmittedTo = null,
    decimal? MinTotal = null,
    decimal? MaxTotal = null,
    int? Page = null,
    int? PageSize = null) : IPagedQuery;
