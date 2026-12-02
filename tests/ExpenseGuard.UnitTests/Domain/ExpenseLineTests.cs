using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.UnitTests.Domain;

public class ExpenseLineTests
{
    private static string AddLineError(LineDetails details, bool mileage = false)
    {
        var category = mileage ? TestData.MileageCategory() : TestData.Category();
        return Assert.Throws<BusinessRuleException>(() => TestData.Claim().AddLine(category, details, TestData.Now)).Code;
    }

    [Fact]
    public void Standard_line_keeps_what_was_entered()
    {
        var claim = TestData.Claim();
        var date = TestData.Today.AddDays(-3);

        var line = claim.AddLine(TestData.Category(4), new LineDetails(date, "  Lunch  ", 12.40m, null, true), TestData.Now);

        Assert.Equal(4, line.CategoryId);
        Assert.Equal(date, line.ExpenseDate);
        Assert.Equal("Lunch", line.Description);
        Assert.Equal(12.40m, line.Amount);
        Assert.True(line.HasReceipt);
        Assert.Null(line.DistanceKm);
        Assert.Null(line.MileageRatePerKm);
    }

    [Fact]
    public void Mileage_line_keeps_the_distance_and_the_rate_used()
    {
        var line = TestData.Claim().AddLine(TestData.MileageCategory(rate: 0.3m), TestData.Distance(120m), TestData.Now);

        Assert.Equal(120m, line.DistanceKm);
        Assert.Equal(0.3m, line.MileageRatePerKm);
        Assert.Equal(36m, line.Amount);
        Assert.False(line.HasReceipt);
    }

    [Fact]
    public void Mileage_line_amount_does_not_change_when_the_rate_changes_later()
    {
        var category = TestData.MileageCategory(rate: 0.3m);
        var line = TestData.Claim().AddLine(category, TestData.Distance(100m), TestData.Now);

        category.ChangePolicy(new PolicySettings(null, null, null, 0.5m));

        Assert.Equal(30m, line.Amount);
        Assert.Equal(0.3m, line.MileageRatePerKm);
    }

    [Fact]
    public void Standard_line_needs_an_amount()
    {
        Assert.Equal("amount_required", AddLineError(TestData.Line(amount: null)));
    }

    [Fact]
    public void Standard_line_does_not_take_a_distance()
    {
        Assert.Equal("distance_not_allowed", AddLineError(new LineDetails(TestData.Today, "Taxi", 10m, 5m, true)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-12.5)]
    public void Standard_line_amount_must_be_positive(double amount)
    {
        Assert.Equal("invalid_amount", AddLineError(TestData.Line((decimal)amount)));
    }

    [Fact]
    public void Standard_line_amount_has_at_most_two_decimals()
    {
        Assert.Equal("invalid_amount", AddLineError(TestData.Line(10.123m)));
    }

    [Fact]
    public void Mileage_line_does_not_take_an_amount()
    {
        Assert.Equal("mileage_amount_not_allowed", AddLineError(new LineDetails(TestData.Today, "Trip", 10m, 5m, false), mileage: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-3)]
    public void Mileage_line_needs_a_positive_distance(int? distance)
    {
        Assert.Equal("distance_required", AddLineError(new LineDetails(TestData.Today, "Trip", null, distance, false), mileage: true));
    }

    [Fact]
    public void Mileage_line_distance_has_an_upper_limit()
    {
        Assert.Equal("distance_too_large", AddLineError(TestData.Distance(ExpenseLine.MaxDistanceKm + 0.01m), mileage: true));
    }

    [Fact]
    public void Mileage_line_distance_at_the_upper_limit_is_accepted()
    {
        var line = TestData.Claim().AddLine(TestData.MileageCategory(), TestData.Distance(ExpenseLine.MaxDistanceKm), TestData.Now);

        Assert.Equal(2250m, line.Amount);
    }

    [Fact]
    public void Mileage_line_distance_has_at_most_two_decimals()
    {
        Assert.Equal("invalid_distance", AddLineError(TestData.Distance(10.125m), mileage: true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Line_needs_a_description(string description)
    {
        Assert.Equal("required", AddLineError(TestData.Line(description: description)));
    }

    [Fact]
    public void Line_description_has_a_maximum_length()
    {
        Assert.Equal("too_long", AddLineError(TestData.Line(description: new string('x', ExpenseLine.DescriptionMaxLength + 1))));
    }

    [Fact]
    public void Inactive_category_cannot_be_used()
    {
        var category = TestData.Category();
        category.Deactivate();

        var exception = Assert.Throws<BusinessRuleException>(() => TestData.Claim().AddLine(category, TestData.Line(), TestData.Now));

        Assert.Equal("category_inactive", exception.Code);
    }

    [Fact]
    public void Failed_update_leaves_the_line_unchanged()
    {
        var category = TestData.Category();
        var claim = TestData.ClaimWithLines(category, 10m);

        Assert.Throws<BusinessRuleException>(() => claim.UpdateLine(1, category, TestData.Line(-1m), TestData.Now));

        Assert.Equal(10m, claim.Lines[0].Amount);
        Assert.Equal(10m, claim.Total);
    }
}
