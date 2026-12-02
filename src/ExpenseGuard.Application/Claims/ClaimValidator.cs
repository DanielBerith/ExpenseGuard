using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Application.Claims;

public static class ClaimValidator
{
    public const decimal MaxLineAmount = 1_000_000m;
    public static readonly DateOnly EarliestExpenseDate = new(2000, 1, 1);

    public static ValidationResult Validate(CreateClaimRequest request) => new ValidationBuilder()
        .Id(request.EmployeeId, "employeeId")
        .Required(request.Title, "title", ExpenseClaim.TitleMaxLength)
        .Build();

    public static ValidationResult Validate(UpdateClaimRequest request) => new ValidationBuilder()
        .Required(request.Title, "title", ExpenseClaim.TitleMaxLength)
        .Build();

    public static ValidationResult Validate(LineRequest request) => new ValidationBuilder()
        .Id(request.CategoryId, "categoryId")
        .Required(request.ExpenseDate, "expenseDate")
        .Must(request.ExpenseDate is null || request.ExpenseDate >= EarliestExpenseDate, "expenseDate", "Must be on or after 2000-01-01.")
        .Required(request.Description, "description", ExpenseLine.DescriptionMaxLength)
        .Decimal(request.Amount, "amount", 0m, MaxLineAmount, Money.Decimals)
        .Decimal(request.DistanceKm, "distanceKm", 0m, ExpenseLine.MaxDistanceKm, Money.Decimals)
        .Must(request.Amount is null || request.DistanceKm is null, "amount", "Give either an amount or a distance, not both.")
        .Must(request.Amount is not null || request.DistanceKm is not null, "amount", "Give an amount, or a distance for mileage.")
        .Build();

    public static ValidationResult Validate(ApproveClaimRequest request) => new ValidationBuilder()
        .Optional(request.Comment, "comment", ClaimDecision.CommentMaxLength)
        .Build();

    public static ValidationResult Validate(RejectClaimRequest request) => new ValidationBuilder()
        .Required(request.Reason, "reason", ClaimDecision.CommentMaxLength)
        .Build();

    public static ValidationResult Validate(PayClaimRequest request) => new ValidationBuilder()
        .Optional(request.PaymentReference, "paymentReference", ExpenseClaim.PaymentReferenceMaxLength)
        .Build();

    public static ValidationResult Validate(ClaimQuery query) => new ValidationBuilder()
        .Id(query.EmployeeId, "employeeId", required: false)
        .Defined(query.Status, "status")
        .Optional(query.Search, "search", 100)
        .DateRange(query.SubmittedFrom, query.SubmittedTo, "submittedTo", "submittedFrom")
        .Decimal(query.MinTotal, "minTotal", 0m, decimal.MaxValue, Money.Decimals, allowMinimum: true)
        .Decimal(query.MaxTotal, "maxTotal", 0m, decimal.MaxValue, Money.Decimals, allowMinimum: true)
        .Must(query.MinTotal is null || query.MaxTotal is null || query.MinTotal <= query.MaxTotal, "maxTotal", "Must be at least minTotal.")
        .Paging(query)
        .Build();
}
