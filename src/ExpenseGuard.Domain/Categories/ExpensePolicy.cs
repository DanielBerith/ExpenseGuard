using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Domain.Categories;

/// <summary>Spending rules attached to an expense category. A null limit means "no limit".</summary>
public sealed class ExpensePolicy
{
    public const int MileageRateDecimals = 4;

    private ExpensePolicy()
    {
    }

    public decimal? MaxPerLine { get; private set; }

    public decimal? DailyLimit { get; private set; }

    public decimal? ReceiptRequiredAbove { get; private set; }

    public decimal? MileageRatePerKm { get; private set; }

    public static ExpensePolicy Create(CategoryKind kind, PolicySettings settings)
    {
        RequirePositiveMoney(settings.MaxPerLine, "Maximum per line");
        RequirePositiveMoney(settings.DailyLimit, "Daily limit");

        if (settings.ReceiptRequiredAbove is { } threshold)
        {
            if (threshold < 0m)
            {
                throw Invalid("The receipt threshold cannot be negative.");
            }

            if (!Money.HasValidScale(threshold))
            {
                throw Invalid($"The receipt threshold can have at most {Money.Decimals} decimals.");
            }
        }

        if (settings.MaxPerLine is { } max && settings.DailyLimit is { } daily && max > daily)
        {
            throw Invalid("The maximum per line cannot be higher than the daily limit.");
        }

        if (kind == CategoryKind.Mileage)
        {
            if (settings.MileageRatePerKm is not { } rate || rate <= 0m)
            {
                throw Invalid("A mileage category needs a mileage rate greater than zero.");
            }

            if (!Money.HasScaleAtMost(rate, MileageRateDecimals))
            {
                throw Invalid($"The mileage rate can have at most {MileageRateDecimals} decimals.");
            }
        }
        else if (settings.MileageRatePerKm is not null)
        {
            throw Invalid("Only mileage categories can have a mileage rate.");
        }

        return new ExpensePolicy
        {
            MaxPerLine = settings.MaxPerLine,
            DailyLimit = settings.DailyLimit,
            ReceiptRequiredAbove = settings.ReceiptRequiredAbove,
            MileageRatePerKm = settings.MileageRatePerKm,
        };
    }

    public bool ExceedsMaxPerLine(decimal amount) => MaxPerLine is { } max && amount > max;

    public bool IsReceiptRequired(decimal amount) => ReceiptRequiredAbove is { } threshold && amount > threshold;

    public PolicySettings ToSettings() => new(MaxPerLine, DailyLimit, ReceiptRequiredAbove, MileageRatePerKm);

    private static void RequirePositiveMoney(decimal? value, string name)
    {
        if (value is not { } amount)
        {
            return;
        }

        if (amount <= 0m)
        {
            throw Invalid($"{name} must be greater than zero.");
        }

        if (!Money.HasValidScale(amount))
        {
            throw Invalid($"{name} can have at most {Money.Decimals} decimals.");
        }
    }

    private static BusinessRuleException Invalid(string message) => new("invalid_policy", message);
}
