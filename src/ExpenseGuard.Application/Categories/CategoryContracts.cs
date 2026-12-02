using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Categories;

namespace ExpenseGuard.Application.Categories;

public sealed record PolicyDto(decimal? MaxPerLine, decimal? DailyLimit, decimal? ReceiptRequiredAbove, decimal? MileageRatePerKm)
{
    public static PolicyDto From(ExpensePolicy policy) =>
        new(policy.MaxPerLine, policy.DailyLimit, policy.ReceiptRequiredAbove, policy.MileageRatePerKm);
}

public sealed record CategoryDto(int Id, string Code, string Name, CategoryKind Kind, PolicyDto Policy, bool IsActive)
{
    public static CategoryDto From(ExpenseCategory category) => new(
        category.Id,
        category.Code,
        category.Name,
        category.Kind,
        PolicyDto.From(category.Policy),
        category.IsActive);
}

public sealed record CreateCategoryRequest(
    string? Code,
    string? Name,
    CategoryKind? Kind,
    decimal? MaxPerLine,
    decimal? DailyLimit,
    decimal? ReceiptRequiredAbove,
    decimal? MileageRatePerKm)
{
    public PolicySettings ToPolicy() => new(MaxPerLine, DailyLimit, ReceiptRequiredAbove, MileageRatePerKm);
}

public sealed record UpdateCategoryRequest(
    string? Name,
    decimal? MaxPerLine,
    decimal? DailyLimit,
    decimal? ReceiptRequiredAbove,
    decimal? MileageRatePerKm)
{
    public PolicySettings ToPolicy() => new(MaxPerLine, DailyLimit, ReceiptRequiredAbove, MileageRatePerKm);
}

public sealed record CategoryQuery(
    string? Search = null,
    CategoryKind? Kind = null,
    bool? IsActive = null,
    int? Page = null,
    int? PageSize = null) : IPagedQuery;
