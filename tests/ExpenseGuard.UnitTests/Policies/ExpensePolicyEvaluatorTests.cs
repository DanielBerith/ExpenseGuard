using System.Globalization;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Policies;

namespace ExpenseGuard.UnitTests.Policies;

public class ExpensePolicyEvaluatorTests
{
    private static readonly DateOnly Today = TestData.Today;
    private static readonly DateOnly Yesterday = Today.AddDays(-1);
    private readonly ExpensePolicyEvaluator _evaluator = new();

    private static PolicyCategory Category(int id, decimal? max = null, decimal? daily = null, decimal? receipt = null, bool active = true) =>
        new(id, $"Category {id}", active, ExpensePolicy.Create(CategoryKind.Standard, new PolicySettings(max, daily, receipt, null)));

    private static PolicyLine Line(int id, int categoryId, decimal amount, DateOnly? date = null, bool receipt = true) =>
        new(id, categoryId, date ?? Yesterday, amount, receipt);

    private static PolicyCheckInput Input(
        IEnumerable<PolicyLine> lines,
        IEnumerable<PolicyCategory> categories,
        IEnumerable<PriorSpend>? prior = null,
        bool employeeActive = true) =>
        new(employeeActive, Today, lines.ToList(), categories.ToDictionary(c => c.Id), (prior ?? []).ToList());

    private PolicyCheckResult Evaluate(PolicyLine line, PolicyCategory category) =>
        _evaluator.Evaluate(Input([line], [category]));

    [Fact]
    public void Empty_claim_cannot_be_submitted()
    {
        var result = _evaluator.Evaluate(Input([], []));

        var violation = Assert.Single(result.Violations);
        Assert.Equal(ViolationCodes.EmptyClaim, violation.Code);
        Assert.Empty(violation.LineIds);
        Assert.True(result.HasViolations);
    }

    [Fact]
    public void Inactive_employee_and_empty_claim_are_both_reported()
    {
        var result = _evaluator.Evaluate(Input([], [], employeeActive: false));

        Assert.Equal([ViolationCodes.EmployeeInactive, ViolationCodes.EmptyClaim], result.Violations.Select(v => v.Code));
    }

    [Fact]
    public void Inactive_employee_is_reported_even_when_the_lines_are_fine()
    {
        var result = _evaluator.Evaluate(Input([Line(1, 1, 10m)], [Category(1)], employeeActive: false));

        Assert.Equal(ViolationCodes.EmployeeInactive, Assert.Single(result.Violations).Code);
    }

    [Fact]
    public void Claim_within_every_limit_passes()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(1, 1, 50m), Line(2, 1, 30m), Line(3, 2, 200m, Today)],
            [Category(1, max: 60m, daily: 100m, receipt: 25m), Category(2, max: 250m)]));

        Assert.False(result.HasViolations);
        Assert.Empty(result.Violations);
    }

    [Fact]
    public void Line_above_the_maximum_is_reported_with_amount_and_limit()
    {
        var result = Evaluate(Line(4, 1, 75m), Category(1, max: 60m));

        var violation = Assert.Single(result.Violations);
        Assert.Equal(ViolationCodes.MaxPerLineExceeded, violation.Code);
        Assert.Equal([4], violation.LineIds);
        Assert.Equal(1, violation.CategoryId);
        Assert.Equal(Yesterday, violation.ExpenseDate);
        Assert.Equal(75m, violation.Amount);
        Assert.Equal(60m, violation.Limit);
        Assert.Equal("Line 4: 75.00 is more than the Category 1 maximum of 60.00 per line.", violation.Message);
    }

    [Fact]
    public void Line_exactly_at_the_maximum_passes()
    {
        Assert.False(Evaluate(Line(1, 1, 60m), Category(1, max: 60m)).HasViolations);
    }

    [Fact]
    public void Missing_receipt_above_the_threshold_is_reported()
    {
        var result = Evaluate(Line(2, 1, 30m, receipt: false), Category(1, receipt: 25m));

        var violation = Assert.Single(result.Violations);
        Assert.Equal(ViolationCodes.ReceiptMissing, violation.Code);
        Assert.Equal(25m, violation.Limit);
        Assert.Equal(30m, violation.Amount);
    }

    [Fact]
    public void Receipt_at_the_threshold_is_not_required()
    {
        Assert.False(Evaluate(Line(1, 1, 25m, receipt: false), Category(1, receipt: 25m)).HasViolations);
    }

    [Fact]
    public void Line_with_a_receipt_above_the_threshold_passes()
    {
        Assert.False(Evaluate(Line(1, 1, 100m, receipt: true), Category(1, receipt: 25m)).HasViolations);
    }

    [Fact]
    public void Expense_dated_after_today_is_reported()
    {
        var result = Evaluate(Line(3, 1, 10m, Today.AddDays(1)), Category(1));

        var violation = Assert.Single(result.Violations);
        Assert.Equal(ViolationCodes.FutureDate, violation.Code);
        Assert.Contains("2026-03-17", violation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Expense_dated_today_is_fine()
    {
        Assert.False(Evaluate(Line(1, 1, 10m, Today), Category(1)).HasViolations);
    }

    [Fact]
    public void Line_in_an_inactive_category_is_reported()
    {
        var result = Evaluate(Line(1, 9, 10m), Category(9, active: false));

        var violation = Assert.Single(result.Violations);
        Assert.Equal(ViolationCodes.CategoryInactive, violation.Code);
        Assert.Equal(9, violation.CategoryId);
    }

    [Fact]
    public void One_line_can_break_several_rules()
    {
        var result = Evaluate(Line(1, 1, 80m, Today.AddDays(2), receipt: false), Category(1, max: 60m, receipt: 25m, active: false));

        Assert.Equal(
            [ViolationCodes.CategoryInactive, ViolationCodes.FutureDate, ViolationCodes.MaxPerLineExceeded, ViolationCodes.ReceiptMissing],
            result.Violations.Select(v => v.Code));
    }

    [Fact]
    public void Lines_on_the_same_day_and_category_are_added_up_for_the_daily_limit()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(1, 1, 60m), Line(2, 1, 50m)],
            [Category(1, daily: 100m)]));

        var violation = Assert.Single(result.Violations);
        Assert.Equal(ViolationCodes.DailyLimitExceeded, violation.Code);
        Assert.Equal([1, 2], violation.LineIds);
        Assert.Equal(110m, violation.Amount);
        Assert.Equal(100m, violation.Limit);
        Assert.Equal("Category 1 on 2026-03-15: 110.00 is more than the daily limit of 100.00.", violation.Message);
    }

    [Fact]
    public void Daily_total_equal_to_the_limit_passes()
    {
        var result = _evaluator.Evaluate(Input([Line(1, 1, 60m), Line(2, 1, 40m)], [Category(1, daily: 100m)]));

        Assert.False(result.HasViolations);
    }

    [Fact]
    public void Daily_limit_is_per_day()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(1, 1, 80m, Yesterday), Line(2, 1, 80m, Today)],
            [Category(1, daily: 100m)]));

        Assert.False(result.HasViolations);
    }

    [Fact]
    public void Daily_limit_is_per_category()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(1, 1, 80m), Line(2, 2, 80m)],
            [Category(1, daily: 100m), Category(2, daily: 100m)]));

        Assert.False(result.HasViolations);
    }

    [Fact]
    public void Each_day_over_the_limit_is_a_separate_violation_ordered_by_date()
    {
        var twoDaysAgo = Today.AddDays(-2);
        var result = _evaluator.Evaluate(Input(
            [Line(1, 1, 120m, Yesterday), Line(2, 1, 150m, twoDaysAgo)],
            [Category(1, daily: 100m)]));

        Assert.Equal(2, result.Violations.Count);
        Assert.Equal([twoDaysAgo, Yesterday], result.Violations.Select(v => v.ExpenseDate!.Value));
    }

    [Fact]
    public void Spending_on_other_claims_counts_towards_the_daily_limit()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(5, 1, 120m)],
            [Category(1, daily: 250m)],
            [new PriorSpend(1, Yesterday, 180m)]));

        var violation = Assert.Single(result.Violations);
        Assert.Equal(300m, violation.Amount);
        Assert.Equal([5], violation.LineIds);
        Assert.Equal("Category 1 on 2026-03-15: 300.00 including 180.00 on other claims is more than the daily limit of 250.00.", violation.Message);
    }

    [Fact]
    public void Spending_on_other_days_or_categories_does_not_count()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(1, 1, 120m)],
            [Category(1, daily: 150m)],
            [new PriorSpend(1, Today, 100m), new PriorSpend(2, Yesterday, 100m)]));

        Assert.False(result.HasViolations);
    }

    [Fact]
    public void Categories_without_a_daily_limit_ignore_daily_totals()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(1, 1, 500m), Line(2, 1, 700m)],
            [Category(1)],
            [new PriorSpend(1, Yesterday, 10_000m)]));

        Assert.False(result.HasViolations);
    }

    [Fact]
    public void Line_violations_come_before_daily_limit_violations()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(1, 1, 70m, receipt: false), Line(2, 1, 50m)],
            [Category(1, max: 100m, daily: 100m, receipt: 25m)]));

        Assert.Equal([ViolationCodes.ReceiptMissing, ViolationCodes.DailyLimitExceeded], result.Violations.Select(v => v.Code));
    }

    [Fact]
    public void Lines_are_checked_in_date_then_id_order()
    {
        var result = _evaluator.Evaluate(Input(
            [Line(3, 1, 90m, Yesterday), Line(1, 1, 90m, Today), Line(2, 1, 90m, Yesterday)],
            [Category(1, max: 50m)]));

        Assert.Equal([2, 3, 1], result.Violations.Select(v => v.LineIds.Single()));
    }

    [Fact]
    public void A_line_with_a_category_that_was_not_supplied_is_a_programming_error()
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(Input([Line(1, 42, 10m)], [Category(1)])));
    }

    [Fact]
    public void Messages_use_invariant_number_formatting()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            var violation = Assert.Single(Evaluate(Line(1, 1, 1234.5m), Category(1, max: 1000m)).Violations);

            Assert.Contains("1234.50", violation.Message, StringComparison.Ordinal);
            Assert.Contains("1000.00", violation.Message, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Passed_result_has_no_violations()
    {
        Assert.False(PolicyCheckResult.Passed.HasViolations);
        Assert.Empty(PolicyCheckResult.Passed.Violations);
    }
}
