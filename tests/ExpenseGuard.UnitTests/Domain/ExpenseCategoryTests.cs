using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.UnitTests.Domain;

public class ExpenseCategoryTests
{
    [Fact]
    public void New_category_is_active_with_an_upper_case_code()
    {
        var category = new ExpenseCategory(" meals ", " Meals ", CategoryKind.Standard, new PolicySettings(60m, 100m, 25m, null));

        Assert.Equal("MEALS", category.Code);
        Assert.Equal("Meals", category.Name);
        Assert.Equal(CategoryKind.Standard, category.Kind);
        Assert.True(category.IsActive);
        Assert.Equal(60m, category.Policy.MaxPerLine);
    }

    [Fact]
    public void New_category_rejects_a_policy_that_does_not_fit_its_kind()
    {
        Assert.Throws<BusinessRuleException>(() =>
            new ExpenseCategory("MILEAGE", "Mileage", CategoryKind.Mileage, new PolicySettings(null, null, null, null)));
    }

    [Fact]
    public void Rename_changes_only_the_name()
    {
        var category = TestData.Category();

        category.Rename("Meals and drinks");

        Assert.Equal("Meals and drinks", category.Name);
        Assert.Equal("MEALS", category.Code);
    }

    [Fact]
    public void Change_policy_replaces_the_limits()
    {
        var category = TestData.Category(maxPerLine: 60m);

        category.ChangePolicy(new PolicySettings(80m, 120m, 30m, null));

        Assert.Equal(80m, category.Policy.MaxPerLine);
        Assert.Equal(120m, category.Policy.DailyLimit);
        Assert.Equal(30m, category.Policy.ReceiptRequiredAbove);
    }

    [Fact]
    public void Change_policy_keeps_the_kind_rules()
    {
        var category = TestData.MileageCategory();

        Assert.Throws<BusinessRuleException>(() => category.ChangePolicy(new PolicySettings(100m, null, null, null)));
        Assert.Equal(0.45m, category.Policy.MileageRatePerKm);
    }

    [Theory]
    [InlineData(100, 45)]
    [InlineData(35.5, 15.98)]
    [InlineData(0.01, 0)]
    [InlineData(1.12, 0.5)]
    public void Mileage_amount_is_distance_times_rate_rounded_to_cents(double distance, double expected)
    {
        Assert.Equal((decimal)expected, TestData.MileageCategory().CalculateMileageAmount((decimal)distance));
    }

    [Fact]
    public void Mileage_amount_cannot_be_calculated_for_a_standard_category()
    {
        var exception = Assert.Throws<BusinessRuleException>(() => TestData.Category().CalculateMileageAmount(10m));

        Assert.Equal("not_mileage_category", exception.Code);
    }

    [Fact]
    public void Deactivate_and_activate_change_the_flag()
    {
        var category = TestData.Category();

        category.Deactivate();
        Assert.False(category.IsActive);
        Assert.Equal("category_already_inactive", Assert.Throws<BusinessRuleException>(category.Deactivate).Code);

        category.Activate();
        Assert.True(category.IsActive);
        Assert.Equal("category_already_active", Assert.Throws<BusinessRuleException>(category.Activate).Code);
    }
}
