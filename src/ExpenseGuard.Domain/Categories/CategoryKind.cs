namespace ExpenseGuard.Domain.Categories;

public enum CategoryKind
{
    /// <summary>The employee enters the amount spent.</summary>
    Standard,

    /// <summary>The employee enters a distance and the amount is distance times the mileage rate.</summary>
    Mileage,
}
