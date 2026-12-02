using System.Net;
using System.Text.Json;
using ExpenseGuard.Application.Categories;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Policies;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class PolicyCheckApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api();

    private static string[] ViolationCodesOf(JsonElement problem) =>
        problem.GetProperty("violations").EnumerateArray().Select(v => v.GetProperty("code").GetString()!).ToArray();

    private Task<PolicyCheckDto> CheckAsync(int claimId) =>
        _api.Client.GetOkAsync<PolicyCheckDto>($"/api/claims/{claimId}/policy-check");

    [Fact]
    public async Task Submitting_a_claim_that_breaks_policy_returns_every_violation()
    {
        var employee = await _api.CreateEmployeeAsync();
        var meals = await _api.CreateCategoryAsync(maxPerLine: 60m, dailyLimit: 100m, receiptRequiredAbove: 25m);
        var claim = await _api.CreateClaimAsync(employee.Id);
        var tooHigh = await _api.AddLineAsync(claim.Id, meals.Id, 75m, receipt: true);
        var noReceipt = await _api.AddLineAsync(claim.Id, meals.Id, 40m, receipt: false);

        var problem = await (await _api.SubmitAsync(claim.Id)).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("policy_violation", problem.Code());
        Assert.Equal(
            [ViolationCodes.MaxPerLineExceeded, ViolationCodes.ReceiptMissing, ViolationCodes.DailyLimitExceeded],
            ViolationCodesOf(problem));
        var daily = problem.GetProperty("violations")[2];
        Assert.Equal([tooHigh.Id, noReceipt.Id], daily.GetProperty("lineIds").EnumerateArray().Select(i => i.GetInt32()));
        Assert.Equal(115m, daily.GetProperty("amount").GetDecimal());
        Assert.Equal(100m, daily.GetProperty("limit").GetDecimal());
        Assert.Equal(ClaimStatus.Draft, (await _api.GetClaimAsync(claim.Id)).Status);
    }

    [Fact]
    public async Task Policy_check_reports_without_changing_the_claim()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync(maxPerLine: 10m);
        var claim = await _api.CreateClaimAsync(employee.Id);
        await _api.AddLineAsync(claim.Id, category.Id, 11m);

        var result = await CheckAsync(claim.Id);

        Assert.False(result.Passed);
        Assert.Equal(ViolationCodes.MaxPerLineExceeded, Assert.Single(result.Violations).Code);
        Assert.Equal(ClaimStatus.Draft, (await _api.GetClaimAsync(claim.Id)).Status);
    }

    [Fact]
    public async Task Clean_claim_passes_the_check()
    {
        var draft = await _api.DraftClaimAsync();

        var result = await CheckAsync(draft.Claim.Id);

        Assert.True(result.Passed);
        Assert.Empty(result.Violations);
        Assert.Equal(draft.Claim.Id, result.ClaimId);
    }

    [Fact]
    public async Task Empty_claim_cannot_be_submitted()
    {
        var employee = await _api.CreateEmployeeAsync();
        var claim = await _api.CreateClaimAsync(employee.Id);

        var problem = await (await _api.SubmitAsync(claim.Id)).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal([ViolationCodes.EmptyClaim], ViolationCodesOf(problem));
    }

    [Fact]
    public async Task Fixing_the_lines_allows_submission()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync(receiptRequiredAbove: 20m);
        var claim = await _api.CreateClaimAsync(employee.Id);
        var line = await _api.AddLineAsync(claim.Id, category.Id, 30m, receipt: false);
        await (await _api.SubmitAsync(claim.Id)).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        await _api.Client.PutJsonAsync($"/api/claims/{claim.Id}/lines/{line.Id}", new LineRequest(category.Id, TestApi.Yesterday, "Expense", 30m, null, true));

        var submitted = await (await _api.SubmitAsync(claim.Id)).ReadAsync<ClaimDetailDto>();
        Assert.Equal(ClaimStatus.Submitted, submitted.Status);
    }

    [Fact]
    public async Task Future_dated_line_passes_once_the_date_arrives()
    {
        var localFactory = new ApiFactory();
        await using (localFactory)
        {
            var api = localFactory.Api();
            var tomorrow = DateOnly.FromDateTime(localFactory.Time.GetUtcNow().UtcDateTime).AddDays(1);
            var draft = await api.DraftClaimAsync(date: tomorrow);

            var before = await api.Client.GetOkAsync<PolicyCheckDto>($"/api/claims/{draft.Claim.Id}/policy-check");
            localFactory.Time.Advance(TimeSpan.FromDays(1));
            var after = await api.Client.GetOkAsync<PolicyCheckDto>($"/api/claims/{draft.Claim.Id}/policy-check");

            Assert.Equal(ViolationCodes.FutureDate, Assert.Single(before.Violations).Code);
            Assert.True(after.Passed);
        }
    }

    [Fact]
    public async Task Daily_limit_counts_submitted_approved_and_paid_claims_only()
    {
        var employee = await _api.CreateEmployeeAsync();
        var lodging = await _api.CreateCategoryAsync(dailyLimit: 250m);
        var date = TestApi.Yesterday.AddDays(-7);

        async Task<int> ClaimWithLodgingAsync(decimal amount)
        {
            var claim = await _api.CreateClaimAsync(employee.Id);
            await _api.AddLineAsync(claim.Id, lodging.Id, amount, date);
            return claim.Id;
        }

        var approved = await ClaimWithLodgingAsync(100m);
        await _api.SubmitAsync(approved);
        await _api.ApproveAsync(approved);
        var rejected = await ClaimWithLodgingAsync(200m);
        await _api.SubmitAsync(rejected);
        await _api.RejectAsync(rejected, "Wrong date");
        await ClaimWithLodgingAsync(200m);
        var candidate = await ClaimWithLodgingAsync(160m);

        var result = await CheckAsync(candidate);

        var violation = Assert.Single(result.Violations);
        Assert.Equal(ViolationCodes.DailyLimitExceeded, violation.Code);
        Assert.Equal(260m, violation.Amount);
        Assert.Contains("including 100.00 on other claims", violation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_employees_spending_does_not_count()
    {
        var lodging = await _api.CreateCategoryAsync(dailyLimit: 100m);
        var other = await _api.CreateEmployeeAsync();
        var otherClaim = await _api.CreateClaimAsync(other.Id);
        await _api.AddLineAsync(otherClaim.Id, lodging.Id, 90m);
        await _api.SubmitAsync(otherClaim.Id);
        var employee = await _api.CreateEmployeeAsync();
        var claim = await _api.CreateClaimAsync(employee.Id);
        await _api.AddLineAsync(claim.Id, lodging.Id, 90m);

        Assert.True((await CheckAsync(claim.Id)).Passed);
    }

    [Fact]
    public async Task Category_deactivated_after_the_line_was_added_is_reported()
    {
        var draft = await _api.DraftClaimAsync();
        await _api.Client.PostAsync($"/api/categories/{draft.Category.Id}/deactivate", null);

        var problem = await (await _api.SubmitAsync(draft.Claim.Id)).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal([ViolationCodes.CategoryInactive], ViolationCodesOf(problem));
    }

    [Fact]
    public async Task Employee_deactivated_after_the_claim_was_raised_is_reported()
    {
        var draft = await _api.DraftClaimAsync();
        await _api.Client.PostAsync($"/api/employees/{draft.Employee.Id}/deactivate", null);

        var result = await CheckAsync(draft.Claim.Id);

        Assert.Equal(ViolationCodes.EmployeeInactive, Assert.Single(result.Violations).Code);
    }

    [Fact]
    public async Task Policy_changes_apply_at_submission_time()
    {
        var draft = await _api.DraftClaimAsync(amount: 80m);
        await _api.Client.PutJsonAsync($"/api/categories/{draft.Category.Id}", new UpdateCategoryRequest("Tightened", 50m, null, null, null));

        var problem = await (await _api.SubmitAsync(draft.Claim.Id)).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal([ViolationCodes.MaxPerLineExceeded], ViolationCodesOf(problem));
    }
}
