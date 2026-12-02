using ExpenseGuard.Domain.Common;
using ExpenseGuard.Domain.Reporting;

namespace ExpenseGuard.UnitTests.Reporting;

public class MonthlyTotalsCalculatorTests
{
    private static readonly ReportingPeriod March = new(2026, 3);
    private readonly MonthlyTotalsCalculator _calculator = new();

    private static SpendItem Item(int employee, int category, decimal amount, DateOnly? date = null) => new(
        employee,
        $"E{employee:000}",
        $"Employee {employee:000}",
        category,
        $"CAT{category}",
        $"Category {category}",
        date ?? new DateOnly(2026, 3, 10),
        amount);

    [Fact]
    public void Lines_are_totalled_per_employee_and_category()
    {
        var totals = _calculator.Calculate(March, [Item(1, 1, 10m), Item(1, 1, 15m), Item(1, 2, 7m), Item(2, 1, 3m)]);

        Assert.Equal(3, totals.Rows.Count);
        var row = totals.Rows[0];
        Assert.Equal((1, 1, 2, 25m), (row.EmployeeId, row.CategoryId, row.LineCount, row.Total));
        Assert.Equal((1, 2, 1, 7m), (totals.Rows[1].EmployeeId, totals.Rows[1].CategoryId, totals.Rows[1].LineCount, totals.Rows[1].Total));
        Assert.Equal((2, 1, 1, 3m), (totals.Rows[2].EmployeeId, totals.Rows[2].CategoryId, totals.Rows[2].LineCount, totals.Rows[2].Total));
    }

    [Fact]
    public void Employee_and_category_subtotals_add_up_to_the_grand_total()
    {
        var totals = _calculator.Calculate(March, [Item(1, 1, 10m), Item(1, 2, 20m), Item(2, 1, 30m), Item(2, 2, 40.5m)]);

        Assert.Equal([30m, 70.5m], totals.Employees.Select(e => e.Total));
        Assert.Equal([40m, 60.5m], totals.Categories.Select(c => c.Total));
        Assert.Equal(100.5m, totals.GrandTotal);
        Assert.Equal(4, totals.LineCount);
        Assert.Equal(totals.GrandTotal, totals.Employees.Sum(e => e.Total));
        Assert.Equal(totals.GrandTotal, totals.Categories.Sum(c => c.Total));
    }

    [Fact]
    public void Items_outside_the_month_are_ignored()
    {
        var totals = _calculator.Calculate(March,
        [
            Item(1, 1, 10m, new DateOnly(2026, 2, 28)),
            Item(1, 1, 20m, new DateOnly(2026, 3, 1)),
            Item(1, 1, 30m, new DateOnly(2026, 3, 31)),
            Item(1, 1, 40m, new DateOnly(2026, 4, 1)),
            Item(1, 1, 50m, new DateOnly(2025, 3, 15)),
        ]);

        Assert.Equal(50m, totals.GrandTotal);
        Assert.Equal(2, totals.LineCount);
    }

    [Fact]
    public void Rows_are_ordered_by_employee_number_then_category_code()
    {
        var totals = _calculator.Calculate(March, [Item(3, 2, 1m), Item(1, 3, 1m), Item(3, 1, 1m), Item(1, 1, 1m)]);

        Assert.Equal(
            [("E001", "CAT1"), ("E001", "CAT3"), ("E003", "CAT1"), ("E003", "CAT2")],
            totals.Rows.Select(r => (r.EmployeeNumber, r.CategoryCode)));
        Assert.Equal(["E001", "E003"], totals.Employees.Select(e => e.EmployeeNumber));
        Assert.Equal(["CAT1", "CAT2", "CAT3"], totals.Categories.Select(c => c.CategoryCode));
    }

    [Fact]
    public void Subtotals_count_lines()
    {
        var totals = _calculator.Calculate(March, [Item(1, 1, 1m), Item(1, 1, 1m), Item(1, 2, 1m)]);

        Assert.Equal(3, Assert.Single(totals.Employees).LineCount);
        Assert.Equal([2, 1], totals.Categories.Select(c => c.LineCount));
    }

    [Fact]
    public void No_items_give_an_empty_report()
    {
        var totals = _calculator.Calculate(March, []);

        Assert.Empty(totals.Rows);
        Assert.Empty(totals.Employees);
        Assert.Empty(totals.Categories);
        Assert.Equal(0m, totals.GrandTotal);
        Assert.Equal(0, totals.LineCount);
        Assert.Equal(March, totals.Period);
    }

    [Fact]
    public void Leap_day_is_part_of_february()
    {
        var totals = _calculator.Calculate(new ReportingPeriod(2028, 2), [Item(1, 1, 12m, new DateOnly(2028, 2, 29))]);

        Assert.Equal(12m, totals.GrandTotal);
    }

    [Fact]
    public void Names_come_from_the_items()
    {
        var row = Assert.Single(_calculator.Calculate(March, [Item(5, 6, 1m)]).Rows);

        Assert.Equal("Employee 005", row.EmployeeName);
        Assert.Equal("Category 6", row.CategoryName);
    }
}

public class ReportingPeriodTests
{
    [Theory]
    [InlineData(2026, 1, 31)]
    [InlineData(2026, 2, 28)]
    [InlineData(2028, 2, 29)]
    [InlineData(2026, 4, 30)]
    [InlineData(2026, 12, 31)]
    public void Last_day_matches_the_calendar(int year, int month, int lastDay)
    {
        var period = new ReportingPeriod(year, month);

        Assert.Equal(new DateOnly(year, month, 1), period.FirstDay);
        Assert.Equal(new DateOnly(year, month, lastDay), period.LastDay);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public void Month_must_be_between_1_and_12(int month)
    {
        Assert.Throws<BusinessRuleException>(() => new ReportingPeriod(2026, month));
    }

    [Theory]
    [InlineData(ReportingPeriod.MinYear - 1)]
    [InlineData(ReportingPeriod.MaxYear + 1)]
    public void Year_must_be_in_range(int year)
    {
        Assert.Throws<BusinessRuleException>(() => new ReportingPeriod(year, 1));
    }

    [Fact]
    public void Contains_checks_year_and_month()
    {
        var period = new ReportingPeriod(2026, 3);

        Assert.True(period.Contains(new DateOnly(2026, 3, 1)));
        Assert.True(period.Contains(new DateOnly(2026, 3, 31)));
        Assert.False(period.Contains(new DateOnly(2026, 4, 1)));
        Assert.False(period.Contains(new DateOnly(2025, 3, 15)));
    }

    [Fact]
    public void Previous_period_crosses_the_year_boundary()
    {
        Assert.Equal(new ReportingPeriod(2025, 12), new ReportingPeriod(2026, 1).Previous());
        Assert.Equal(new ReportingPeriod(2026, 2), new ReportingPeriod(2026, 3).Previous());
    }

    [Fact]
    public void Containing_uses_the_date_year_and_month()
    {
        Assert.Equal(new ReportingPeriod(2026, 7), ReportingPeriod.Containing(new DateOnly(2026, 7, 19)));
    }
}
