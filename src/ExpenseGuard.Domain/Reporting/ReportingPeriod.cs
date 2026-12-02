using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Domain.Reporting;

public sealed record ReportingPeriod
{
    public const int MinYear = 2000;
    public const int MaxYear = 2100;

    public ReportingPeriod(int year, int month)
    {
        if (year is < MinYear or > MaxYear)
        {
            throw new BusinessRuleException("invalid_period", $"Year must be between {MinYear} and {MaxYear}.");
        }

        if (month is < 1 or > 12)
        {
            throw new BusinessRuleException("invalid_period", "Month must be between 1 and 12.");
        }

        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }

    public DateOnly FirstDay => new(Year, Month, 1);

    public DateOnly LastDay => FirstDay.AddMonths(1).AddDays(-1);

    public static ReportingPeriod Containing(DateOnly date) => new(date.Year, date.Month);

    public bool Contains(DateOnly date) => date.Year == Year && date.Month == Month;

    public ReportingPeriod Previous() => Containing(FirstDay.AddMonths(-1));
}
