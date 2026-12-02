namespace ExpenseGuard.Domain.Reporting;

/// <summary>One expense line as seen by the monthly totals report.</summary>
public sealed record SpendItem(
    int EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    int CategoryId,
    string CategoryCode,
    string CategoryName,
    DateOnly ExpenseDate,
    decimal Amount);

public sealed record MonthlyTotalRow(
    int EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    int CategoryId,
    string CategoryCode,
    string CategoryName,
    int LineCount,
    decimal Total);

public sealed record EmployeeTotal(int EmployeeId, string EmployeeNumber, string EmployeeName, int LineCount, decimal Total);

public sealed record CategoryTotal(int CategoryId, string CategoryCode, string CategoryName, int LineCount, decimal Total);

public sealed record MonthlyTotals(
    ReportingPeriod Period,
    IReadOnlyList<MonthlyTotalRow> Rows,
    IReadOnlyList<EmployeeTotal> Employees,
    IReadOnlyList<CategoryTotal> Categories,
    int LineCount,
    decimal GrandTotal);

/// <summary>Totals expense lines per employee and category for one month, by expense date.</summary>
public sealed class MonthlyTotalsCalculator
{
    public MonthlyTotals Calculate(ReportingPeriod period, IEnumerable<SpendItem> items)
    {
        var inPeriod = items.Where(i => period.Contains(i.ExpenseDate)).ToList();

        var rows = inPeriod
            .GroupBy(i => (i.EmployeeId, i.CategoryId))
            .Select(g =>
            {
                var first = g.First();
                return new MonthlyTotalRow(
                    first.EmployeeId,
                    first.EmployeeNumber,
                    first.EmployeeName,
                    first.CategoryId,
                    first.CategoryCode,
                    first.CategoryName,
                    g.Count(),
                    g.Sum(i => i.Amount));
            })
            .OrderBy(r => r.EmployeeNumber, StringComparer.Ordinal)
            .ThenBy(r => r.CategoryCode, StringComparer.Ordinal)
            .ToList();

        var employees = rows
            .GroupBy(r => r.EmployeeId)
            .Select(g => new EmployeeTotal(g.Key, g.First().EmployeeNumber, g.First().EmployeeName, g.Sum(r => r.LineCount), g.Sum(r => r.Total)))
            .OrderBy(e => e.EmployeeNumber, StringComparer.Ordinal)
            .ToList();

        var categories = rows
            .GroupBy(r => r.CategoryId)
            .Select(g => new CategoryTotal(g.Key, g.First().CategoryCode, g.First().CategoryName, g.Sum(r => r.LineCount), g.Sum(r => r.Total)))
            .OrderBy(c => c.CategoryCode, StringComparer.Ordinal)
            .ToList();

        return new MonthlyTotals(period, rows, employees, categories, inPeriod.Count, inPeriod.Sum(i => i.Amount));
    }
}
