namespace ExpenseGuard.Domain.Claims;

/// <summary>
/// What the employee enters for one expense line. Standard categories take an amount,
/// mileage categories take a distance from which the amount is calculated.
/// </summary>
public sealed record LineDetails(
    DateOnly ExpenseDate,
    string Description,
    decimal? Amount,
    decimal? DistanceKm,
    bool HasReceipt);
