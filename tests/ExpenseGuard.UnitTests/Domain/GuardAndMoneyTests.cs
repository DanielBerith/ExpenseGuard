using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.UnitTests.Domain;

public class GuardAndMoneyTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Text_rejects_missing_values(string? value)
    {
        var exception = Assert.Throws<BusinessRuleException>(() => Guard.Text(value, "Title", 10));

        Assert.Equal("required", exception.Code);
        Assert.Equal("Title is required.", exception.Message);
    }

    [Fact]
    public void Text_trims_the_value()
    {
        Assert.Equal("Lunch", Guard.Text("  Lunch ", "Title", 10));
    }

    [Fact]
    public void Text_accepts_exactly_the_maximum_length()
    {
        Assert.Equal("abcdefghij", Guard.Text("abcdefghij", "Title", 10));
    }

    [Fact]
    public void Text_rejects_values_longer_than_the_maximum_after_trimming()
    {
        var exception = Assert.Throws<BusinessRuleException>(() => Guard.Text("abcdefghijk", "Title", 10));

        Assert.Equal("too_long", exception.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Optional_text_turns_blank_values_into_null(string? value)
    {
        Assert.Null(Guard.OptionalText(value, "Reference", 10));
    }

    [Fact]
    public void Optional_text_still_checks_the_length()
    {
        Assert.Throws<BusinessRuleException>(() => Guard.OptionalText("abcdefghijk", "Reference", 10));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    [InlineData("-100")]
    public void Positive_amount_rejects_zero_and_negative_values(string value)
    {
        var exception = Assert.Throws<BusinessRuleException>(() => Guard.PositiveAmount(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), "Amount"));

        Assert.Equal("invalid_amount", exception.Code);
    }

    [Fact]
    public void Positive_amount_rejects_more_than_two_decimals()
    {
        Assert.Throws<BusinessRuleException>(() => Guard.PositiveAmount(10.001m, "Amount"));
    }

    [Fact]
    public void Positive_amount_returns_valid_values()
    {
        Assert.Equal(0.01m, Guard.PositiveAmount(0.01m, "Amount"));
    }

    [Theory]
    [InlineData("1.005", "1.01")]
    [InlineData("2.675", "2.68")]
    [InlineData("-1.005", "-1.01")]
    [InlineData("15.975", "15.98")]
    [InlineData("3.004", "3.00")]
    public void Round_uses_two_decimals_and_rounds_half_away_from_zero(string input, string expected)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;

        Assert.Equal(decimal.Parse(expected, culture), Money.Round(decimal.Parse(input, culture)));
    }

    [Theory]
    [InlineData("10", true)]
    [InlineData("10.5", true)]
    [InlineData("10.55", true)]
    [InlineData("10.555", false)]
    [InlineData("10.550", true)]
    public void Has_valid_scale_allows_at_most_two_significant_decimals(string input, bool expected)
    {
        Assert.Equal(expected, Money.HasValidScale(decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Has_scale_at_most_supports_other_precisions()
    {
        Assert.True(Money.HasScaleAtMost(0.4512m, 4));
        Assert.False(Money.HasScaleAtMost(0.45123m, 4));
    }

    [Fact]
    public void Format_uses_a_dot_and_two_decimals_whatever_the_culture()
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");

            Assert.Equal("1234.50", Money.Format(1234.5m));
            Assert.Equal("0.00", Money.Format(0m));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }
}
