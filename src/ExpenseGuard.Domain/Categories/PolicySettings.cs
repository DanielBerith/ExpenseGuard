namespace ExpenseGuard.Domain.Categories;

/// <summary>Raw policy values as entered, before they are checked against the category kind.</summary>
public sealed record PolicySettings(
    decimal? MaxPerLine,
    decimal? DailyLimit,
    decimal? ReceiptRequiredAbove,
    decimal? MileageRatePerKm);
