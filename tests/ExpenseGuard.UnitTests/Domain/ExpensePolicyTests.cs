using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.UnitTests.Domain;

public class ExpensePolicyTests
{
    private static ExpensePolicy Standard(decimal? max = null, decimal? daily = null, decimal? receipt = null) =>
        ExpensePolicy.Create(CategoryKind.Standard, new PolicySettings(max, daily, receipt, null));

    private static string RuleMessage(Action action)
    {
        var exception = Assert.Throws<BusinessRuleException>(action);
        Assert.Equal("invalid_policy", exception.Code);
        return exception.Message;
    }

    [Fact]
    public void A_policy_without_limits_allows_everything()
    {
        var policy = Standard();

        Assert.False(policy.ExceedsMaxPerLine(1_000_000m));
        Assert.False(policy.IsReceiptRequired(1_000_000m));
        Assert.Null(policy.DailyLimit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Maximum_per_line_must_be_positive(int value)
    {
        Assert.Contains("Maximum per line", RuleMessage(() => Standard(max: value)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Daily_limit_must_be_positive(int value)
    {
        Assert.Contains("Daily limit", RuleMessage(() => Standard(daily: value)), StringComparison.Ordinal);
    }

    [Fact]
    public void Receipt_threshold_cannot_be_negative()
    {
        Assert.Contains("receipt threshold", RuleMessage(() => Standard(receipt: -0.01m)), StringComparison.Ordinal);
    }

    [Fact]
    public void Receipt_threshold_of_zero_means_every_amount_needs_a_receipt()
    {
        var policy = Standard(receipt: 0m);

        Assert.True(policy.IsReceiptRequired(0.01m));
    }

    [Fact]
    public void Amounts_with_more_than_two_decimals_are_rejected()
    {
        RuleMessage(() => Standard(max: 10.001m));
        RuleMessage(() => Standard(daily: 10.001m));
        RuleMessage(() => Standard(receipt: 10.001m));
    }

    [Fact]
    public void Maximum_per_line_cannot_be_above_the_daily_limit()
    {
        Assert.Contains("cannot be higher", RuleMessage(() => Standard(max: 101m, daily: 100m)), StringComparison.Ordinal);
    }

    [Fact]
    public void Maximum_per_line_may_equal_the_daily_limit()
    {
        var policy = Standard(max: 100m, daily: 100m);

        Assert.Equal(100m, policy.MaxPerLine);
        Assert.Equal(100m, policy.DailyLimit);
    }

    [Fact]
    public void Mileage_policy_needs_a_rate()
    {
        Assert.Contains("mileage rate", RuleMessage(() => ExpensePolicy.Create(CategoryKind.Mileage, new PolicySettings(null, null, null, null))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.45)]
    public void Mileage_rate_must_be_positive(double rate)
    {
        RuleMessage(() => ExpensePolicy.Create(CategoryKind.Mileage, new PolicySettings(null, null, null, (decimal)rate)));
    }

    [Fact]
    public void Mileage_rate_may_have_four_decimals_but_not_five()
    {
        var policy = ExpensePolicy.Create(CategoryKind.Mileage, new PolicySettings(null, null, null, 0.4512m));

        Assert.Equal(0.4512m, policy.MileageRatePerKm);
        RuleMessage(() => ExpensePolicy.Create(CategoryKind.Mileage, new PolicySettings(null, null, null, 0.45123m)));
    }

    [Fact]
    public void Standard_policy_cannot_have_a_mileage_rate()
    {
        Assert.Contains("Only mileage", RuleMessage(() => ExpensePolicy.Create(CategoryKind.Standard, new PolicySettings(null, null, null, 0.45m))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(49.99, false)]
    [InlineData(50.00, false)]
    [InlineData(50.01, true)]
    public void Maximum_per_line_is_exceeded_only_above_the_limit(double amount, bool expected)
    {
        Assert.Equal(expected, Standard(max: 50m).ExceedsMaxPerLine((decimal)amount));
    }

    [Theory]
    [InlineData(24.99, false)]
    [InlineData(25.00, false)]
    [InlineData(25.01, true)]
    public void Receipt_is_required_only_above_the_threshold(double amount, bool expected)
    {
        Assert.Equal(expected, Standard(receipt: 25m).IsReceiptRequired((decimal)amount));
    }

    [Fact]
    public void To_settings_returns_the_values_it_was_created_from()
    {
        var settings = new PolicySettings(60m, 100m, 25m, null);

        Assert.Equal(settings, ExpensePolicy.Create(CategoryKind.Standard, settings).ToSettings());
    }
}
