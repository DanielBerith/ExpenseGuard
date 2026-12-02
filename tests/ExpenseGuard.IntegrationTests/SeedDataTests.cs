using System.Net;
using ExpenseGuard.Application.Categories;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Application.Employees;
using ExpenseGuard.Application.Reports;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Policies;
using ExpenseGuard.Infrastructure.Persistence;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class SeedDataTests(SeededApiFactory factory) : IClassFixture<SeededApiFactory>
{
    private readonly TestApi _api = factory.Api();

    private async Task<IReadOnlyList<ClaimSummaryDto>> ClaimsAsync() =>
        (await _api.Client.GetOkAsync<PagedResult<ClaimSummaryDto>>("/api/claims?pageSize=100")).Items;

    private async Task<PolicyCheckDto> CheckClaimTitledAsync(string title)
    {
        var claim = Assert.Single(await ClaimsAsync(), c => c.Title == title);
        return await _api.Client.GetOkAsync<PolicyCheckDto>($"/api/claims/{claim.Id}/policy-check");
    }

    [Fact]
    public async Task Seed_has_a_claim_in_every_status()
    {
        var statuses = (await ClaimsAsync()).Select(c => c.Status).ToHashSet();

        Assert.Equal(Enum.GetValues<ClaimStatus>().ToHashSet(), statuses);
    }

    [Fact]
    public async Task Seed_has_a_draft_that_passes_policy()
    {
        Assert.True((await CheckClaimTitledAsync("Client meeting")).Passed);
    }

    [Fact]
    public async Task Seed_has_a_draft_breaking_each_line_rule()
    {
        var result = await CheckClaimTitledAsync("Conference week");

        Assert.Equal(
            new[] { ViolationCodes.DailyLimitExceeded, ViolationCodes.FutureDate, ViolationCodes.MaxPerLineExceeded, ViolationCodes.ReceiptMissing },
            result.Violations.Select(v => v.Code).Order());
    }

    [Fact]
    public async Task Seed_has_a_draft_breaking_the_daily_limit_with_another_claim_and_using_an_inactive_category()
    {
        var result = await CheckClaimTitledAsync("Second night");

        Assert.Equal(new[] { ViolationCodes.CategoryInactive, ViolationCodes.DailyLimitExceeded }, result.Violations.Select(v => v.Code).Order());
        Assert.Contains("on other claims", Assert.Single(result.Violations, v => v.Code == ViolationCodes.DailyLimitExceeded).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_has_inactive_employee_and_category_and_a_mileage_category()
    {
        var inactiveEmployees = await _api.Client.GetOkAsync<PagedResult<EmployeeDto>>("/api/employees?isActive=false");
        var inactiveCategories = await _api.Client.GetOkAsync<PagedResult<CategoryDto>>("/api/categories?isActive=false");
        var mileage = await _api.Client.GetOkAsync<PagedResult<CategoryDto>>("/api/categories?kind=Mileage");

        Assert.Equal("E004", Assert.Single(inactiveEmployees.Items).EmployeeNumber);
        Assert.Equal("GIFTS", Assert.Single(inactiveCategories.Items).Code);
        Assert.Equal(0.45m, Assert.Single(mileage.Items).Policy.MileageRatePerKm);
    }

    [Fact]
    public async Task Seed_uses_placeholder_contact_details_only()
    {
        var employees = await _api.Client.GetOkAsync<PagedResult<EmployeeDto>>("/api/employees?pageSize=100");

        Assert.All(employees.Items, e =>
        {
            Assert.EndsWith("@example.com", e.Email, StringComparison.Ordinal);
            Assert.StartsWith("Employee ", e.DisplayName, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Seeded_previous_month_shows_in_the_monthly_report()
    {
        var previousMonth = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime).AddMonths(-1);

        var report = await _api.Client.GetOkAsync<MonthlyTotalsResponse>($"/api/reports/monthly-totals?year={previousMonth.Year}&month={previousMonth.Month}");

        Assert.Equal(["E001", "E002"], report.EmployeeTotals.Select(e => e.EmployeeNumber));
        Assert.Equal(535.50m, report.GrandTotal);
    }

    [Fact]
    public async Task Seeding_again_does_not_duplicate_data()
    {
        var before = (await ClaimsAsync()).Count;

        await factory.Services.InitialiseDatabaseAsync();

        Assert.Equal(before, (await ClaimsAsync()).Count);
        Assert.Equal(7, before);
    }

    [Fact]
    public async Task Seeded_paid_claim_has_a_payment_reference_and_an_approval()
    {
        var paid = Assert.Single(await ClaimsAsync(), c => c.Status == ClaimStatus.Paid);

        var detail = await _api.GetClaimAsync(paid.Id);

        Assert.Equal("PAY-0001", detail.PaymentReference);
        Assert.Equal(DecisionOutcome.Approved, Assert.Single(detail.Decisions).Outcome);
        Assert.Contains(detail.Lines, l => l.DistanceKm == 120m && l.Amount == 54m);
    }

    [Fact]
    public async Task Seeded_rejected_claim_has_a_reason()
    {
        var rejected = Assert.Single(await ClaimsAsync(), c => c.Status == ClaimStatus.Rejected);

        var detail = await _api.GetClaimAsync(rejected.Id);

        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(detail.Decisions).Comment));
        await (await _api.PayAsync(rejected.Id)).ShouldHaveStatusAsync(HttpStatusCode.Conflict);
    }
}
