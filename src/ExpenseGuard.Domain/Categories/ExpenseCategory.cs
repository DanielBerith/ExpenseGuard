using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Domain.Categories;

public sealed class ExpenseCategory : AggregateRoot
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 100;

    private ExpenseCategory()
    {
    }

    public ExpenseCategory(string code, string name, CategoryKind kind, PolicySettings policy)
    {
        Code = Guard.Text(code, "Code", CodeMaxLength).ToUpperInvariant();
        Name = Guard.Text(name, "Name", NameMaxLength);
        Kind = kind;
        Policy = ExpensePolicy.Create(kind, policy);
        IsActive = true;
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public CategoryKind Kind { get; private set; }

    public ExpensePolicy Policy { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public void Rename(string name) => Name = Guard.Text(name, "Name", NameMaxLength);

    public void ChangePolicy(PolicySettings policy) => Policy = ExpensePolicy.Create(Kind, policy);

    public decimal CalculateMileageAmount(decimal distanceKm)
    {
        if (Kind != CategoryKind.Mileage || Policy.MileageRatePerKm is not { } rate)
        {
            throw new BusinessRuleException("not_mileage_category", $"Category {Code} is not a mileage category.");
        }

        return Money.Round(distanceKm * rate);
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            throw new BusinessRuleException("category_already_inactive", $"Category {Code} is already inactive.");
        }

        IsActive = false;
    }

    public void Activate()
    {
        if (IsActive)
        {
            throw new BusinessRuleException("category_already_active", $"Category {Code} is already active.");
        }

        IsActive = true;
    }
}
