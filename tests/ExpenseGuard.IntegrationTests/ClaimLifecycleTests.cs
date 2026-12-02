using System.Net;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class ClaimLifecycleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api("approver1");

    [Fact]
    public async Task Claim_goes_from_draft_to_paid()
    {
        var draft = await _api.DraftClaimAsync(amount: 42.5m, title: "Site visit");
        Assert.Equal(ClaimStatus.Draft, draft.Claim.Status);
        Assert.Equal([ClaimStatus.Submitted], draft.Claim.AllowedTransitions);

        var submitted = await (await _api.SubmitAsync(draft.Claim.Id)).ReadAsync<ClaimDetailDto>();
        var approved = await (await _api.ApproveAsync(draft.Claim.Id, "Fine")).ReadAsync<ClaimDetailDto>();
        var paid = await (await _api.PayAsync(draft.Claim.Id, "PAY-0042")).ReadAsync<ClaimDetailDto>();

        Assert.Equal(ClaimStatus.Submitted, submitted.Status);
        Assert.Equal(factory.Time.GetUtcNow(), submitted.SubmittedAt);
        Assert.Equal([ClaimStatus.Approved, ClaimStatus.Rejected], submitted.AllowedTransitions);
        Assert.Equal(ClaimStatus.Approved, approved.Status);
        var decision = Assert.Single(approved.Decisions);
        Assert.Equal(("approver1", "Fine", DecisionOutcome.Approved, 1), (decision.DecidedBy, decision.Comment, decision.Outcome, decision.Level));
        Assert.Equal(ClaimStatus.Paid, paid.Status);
        Assert.Equal("PAY-0042", paid.PaymentReference);
        Assert.NotNull(paid.PaidAt);
        Assert.Empty(paid.AllowedTransitions);
        Assert.Equal(42.5m, paid.Total);
        Assert.Equal(draft.Employee.EmployeeNumber, paid.EmployeeNumber);
    }

    [Fact]
    public async Task Rejected_claim_keeps_the_reason_and_cannot_be_paid()
    {
        var submitted = await _api.SubmittedClaimAsync();

        var rejected = await (await _api.RejectAsync(submitted.Id, "Duplicate of an earlier claim")).ReadAsync<ClaimDetailDto>();
        var payProblem = await (await _api.PayAsync(submitted.Id)).ProblemAsync(HttpStatusCode.Conflict);

        Assert.Equal(ClaimStatus.Rejected, rejected.Status);
        Assert.Equal("Duplicate of an earlier claim", Assert.Single(rejected.Decisions).Comment);
        Assert.Equal("invalid_status_transition", payProblem.Code());
    }

    [Fact]
    public async Task Reject_without_a_reason_is_a_validation_error()
    {
        var submitted = await _api.SubmittedClaimAsync();

        var problem = await (await _api.RejectAsync(submitted.Id, " ")).ProblemAsync(HttpStatusCode.BadRequest);

        Assert.Equal(["Required."], problem.FieldErrors("reason"));
        Assert.Equal(ClaimStatus.Submitted, (await _api.GetClaimAsync(submitted.Id)).Status);
    }

    [Fact]
    public async Task Approve_and_pay_work_without_a_request_body()
    {
        var submitted = await _api.SubmittedClaimAsync();

        await (await _api.Client.PostAsync($"/api/claims/{submitted.Id}/approve", null)).ShouldHaveStatusAsync(HttpStatusCode.OK);
        var paid = await (await _api.Client.PostAsync($"/api/claims/{submitted.Id}/pay", null)).ReadAsync<ClaimDetailDto>();

        Assert.Equal(ClaimStatus.Paid, paid.Status);
        Assert.Null(paid.PaymentReference);
        Assert.Null(Assert.Single(paid.Decisions).Comment);
    }

    [Fact]
    public async Task Approving_a_draft_is_an_invalid_transition()
    {
        var draft = await _api.DraftClaimAsync();

        var problem = await (await _api.ApproveAsync(draft.Claim.Id)).ProblemAsync(HttpStatusCode.Conflict);

        Assert.Equal("Expense claim cannot move from Draft to Approved.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Paying_a_submitted_claim_is_an_invalid_transition()
    {
        var submitted = await _api.SubmittedClaimAsync();

        await (await _api.PayAsync(submitted.Id)).ProblemAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Submitting_twice_is_an_invalid_transition()
    {
        var submitted = await _api.SubmittedClaimAsync();

        await (await _api.SubmitAsync(submitted.Id)).ProblemAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Rejecting_an_approved_claim_is_an_invalid_transition()
    {
        var approved = await _api.ApprovedClaimAsync();

        await (await _api.RejectAsync(approved.Id, "Too late")).ProblemAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Submitted_claim_cannot_be_edited()
    {
        var submitted = await _api.SubmittedClaimAsync();
        var lineId = submitted.Lines[0].Id;
        var categoryId = submitted.Lines[0].CategoryId;

        var retitle = await (await _api.Client.PutJsonAsync($"/api/claims/{submitted.Id}", new UpdateClaimRequest("New title"))).ProblemAsync(HttpStatusCode.UnprocessableEntity);
        var addLine = await (await _api.PostLineAsync(submitted.Id, new LineRequest(categoryId, TestApi.Yesterday, "Extra", 5m, null, true))).ProblemAsync(HttpStatusCode.UnprocessableEntity);
        var removeLine = await (await _api.Client.DeleteAsync($"/api/claims/{submitted.Id}/lines/{lineId}")).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.All(new[] { retitle, addLine, removeLine }, p => Assert.Equal("claim_not_editable", p.Code()));
    }

    [Fact]
    public async Task Draft_can_be_retitled()
    {
        var draft = await _api.DraftClaimAsync();

        var updated = await (await _api.Client.PutJsonAsync($"/api/claims/{draft.Claim.Id}", new UpdateClaimRequest("  Conference  "))).ReadAsync<ClaimDetailDto>();

        Assert.Equal("Conference", updated.Title);
    }

    [Fact]
    public async Task Draft_can_be_deleted_with_its_lines()
    {
        var draft = await _api.DraftClaimAsync();

        await (await _api.Client.DeleteAsync($"/api/claims/{draft.Claim.Id}")).ShouldHaveStatusAsync(HttpStatusCode.NoContent);

        await (await _api.Client.GetAsync($"/api/claims/{draft.Claim.Id}")).ProblemAsync(HttpStatusCode.NotFound);
        var remainingLines = await factory.WithDbContextAsync(db => Task.FromResult(db.ExpenseLines.Count(l => l.ClaimId == draft.Claim.Id)));
        Assert.Equal(0, remainingLines);
    }

    [Fact]
    public async Task Submitted_claim_cannot_be_deleted()
    {
        var submitted = await _api.SubmittedClaimAsync();

        var problem = await (await _api.Client.DeleteAsync($"/api/claims/{submitted.Id}")).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("claim_not_deletable", problem.Code());
    }

    [Fact]
    public async Task Inactive_employee_cannot_raise_a_claim()
    {
        var employee = await _api.CreateEmployeeAsync();
        await _api.Client.PostAsync($"/api/employees/{employee.Id}/deactivate", null);

        var problem = await (await _api.Client.PostJsonAsync("/api/claims", new CreateClaimRequest(employee.Id, "Trip"))).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("employee_inactive", problem.Code());
    }

    [Fact]
    public async Task Claim_for_an_unknown_employee_returns_404()
    {
        await (await _api.Client.PostJsonAsync("/api/claims", new CreateClaimRequest(987654, "Trip"))).ProblemAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Claim_without_employee_or_title_is_a_validation_error()
    {
        var problem = await (await _api.Client.PostJsonAsync("/api/claims", new CreateClaimRequest(null, null))).ProblemAsync(HttpStatusCode.BadRequest);

        Assert.NotEmpty(problem.FieldErrors("employeeId"));
        Assert.NotEmpty(problem.FieldErrors("title"));
    }

    [Fact]
    public async Task Decision_times_come_from_the_clock()
    {
        var submitted = await _api.SubmittedClaimAsync();
        factory.Time.Advance(TimeSpan.FromHours(3));

        var approved = await (await _api.ApproveAsync(submitted.Id)).ReadAsync<ClaimDetailDto>();

        Assert.Equal(factory.Time.GetUtcNow(), approved.DecidedAt);
        Assert.Equal(factory.Time.GetUtcNow(), approved.Decisions[0].DecidedAt);
        Assert.True(approved.DecidedAt > approved.SubmittedAt);
    }
}
