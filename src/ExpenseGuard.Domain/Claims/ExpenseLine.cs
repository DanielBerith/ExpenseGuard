using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Domain.Claims;

public sealed class ExpenseLine : Entity
{
    public const int DescriptionMaxLength = 200;
    public const decimal MaxDistanceKm = 5000m;

    private ExpenseLine()
    {
    }

    internal ExpenseLine(ExpenseCategory category, LineDetails details)
    {
        Apply(category, details);
    }

    public int ClaimId { get; private set; }

    public int CategoryId { get; private set; }

    public DateOnly ExpenseDate { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public decimal Amount { get; private set; }

    public decimal? DistanceKm { get; private set; }

    /// <summary>The mileage rate used to calculate <see cref="Amount"/>, kept so later rate changes do not alter the line.</summary>
    public decimal? MileageRatePerKm { get; private set; }

    public bool HasReceipt { get; private set; }

    internal void Apply(ExpenseCategory category, LineDetails details)
    {
        if (!category.IsActive)
        {
            throw new BusinessRuleException("category_inactive", $"Category {category.Code} is inactive and cannot be used.");
        }

        var description = Guard.Text(details.Description, "Description", DescriptionMaxLength);

        if (category.Kind == CategoryKind.Mileage)
        {
            ApplyMileage(category, details);
        }
        else
        {
            ApplyStandard(details);
        }

        CategoryId = category.Id;
        ExpenseDate = details.ExpenseDate;
        Description = description;
        HasReceipt = details.HasReceipt;
    }

    private void ApplyMileage(ExpenseCategory category, LineDetails details)
    {
        if (details.Amount is not null)
        {
            throw new BusinessRuleException("mileage_amount_not_allowed", "Mileage lines take a distance; the amount is calculated.");
        }

        if (details.DistanceKm is not { } distance || distance <= 0m)
        {
            throw new BusinessRuleException("distance_required", "Mileage lines need a distance greater than zero.");
        }

        if (distance > MaxDistanceKm)
        {
            throw new BusinessRuleException("distance_too_large", $"A single mileage line cannot exceed {MaxDistanceKm} km.");
        }

        if (!Money.HasValidScale(distance))
        {
            throw new BusinessRuleException("invalid_distance", $"Distance can have at most {Money.Decimals} decimals.");
        }

        DistanceKm = distance;
        MileageRatePerKm = category.Policy.MileageRatePerKm;
        Amount = category.CalculateMileageAmount(distance);
    }

    private void ApplyStandard(LineDetails details)
    {
        if (details.DistanceKm is not null)
        {
            throw new BusinessRuleException("distance_not_allowed", "Only mileage lines take a distance.");
        }

        if (details.Amount is not { } amount)
        {
            throw new BusinessRuleException("amount_required", "Amount is required.");
        }

        Amount = Guard.PositiveAmount(amount, "Amount");
        DistanceKm = null;
        MileageRatePerKm = null;
    }
}
