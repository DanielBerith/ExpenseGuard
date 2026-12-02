using System.Text.RegularExpressions;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Application.Categories;

public static partial class CategoryValidator
{
    public const decimal MaxAmount = 1_000_000m;
    public const decimal MaxMileageRate = 100m;

    public static ValidationResult Validate(CreateCategoryRequest request)
    {
        var builder = new ValidationBuilder()
            .Required(request.Code, "code", ExpenseCategory.CodeMaxLength)
            .Matches(request.Code, "code", CodePattern(), "Must be 2 or more letters, digits, dashes or underscores.")
            .Required(request.Name, "name", ExpenseCategory.NameMaxLength)
            .Required(request.Kind, "kind")
            .Defined(request.Kind, "kind");
        return PolicyRules(builder, request.ToPolicy()).Build();
    }

    public static ValidationResult Validate(UpdateCategoryRequest request)
    {
        var builder = new ValidationBuilder()
            .Required(request.Name, "name", ExpenseCategory.NameMaxLength);
        return PolicyRules(builder, request.ToPolicy()).Build();
    }

    public static ValidationResult Validate(CategoryQuery query) => new ValidationBuilder()
        .Optional(query.Search, "search", 100)
        .Defined(query.Kind, "kind")
        .Paging(query)
        .Build();

    private static ValidationBuilder PolicyRules(ValidationBuilder builder, PolicySettings policy) => builder
        .Decimal(policy.MaxPerLine, "maxPerLine", 0m, MaxAmount, Money.Decimals)
        .Decimal(policy.DailyLimit, "dailyLimit", 0m, MaxAmount, Money.Decimals)
        .Decimal(policy.ReceiptRequiredAbove, "receiptRequiredAbove", 0m, MaxAmount, Money.Decimals, allowMinimum: true)
        .Decimal(policy.MileageRatePerKm, "mileageRatePerKm", 0m, MaxMileageRate, ExpensePolicy.MileageRateDecimals);

    [GeneratedRegex("^[A-Za-z0-9_-]{2,}$")]
    private static partial Regex CodePattern();
}
