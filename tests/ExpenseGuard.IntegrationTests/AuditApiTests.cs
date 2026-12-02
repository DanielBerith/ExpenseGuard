using System.Net;
using ExpenseGuard.Application.Audit;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Application.Employees;
using ExpenseGuard.Domain.Auditing;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class AuditApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api("auditor1");

    private Task<PagedResult<AuditEntryDto>> AuditAsync(string query) =>
        _api.Client.GetOkAsync<PagedResult<AuditEntryDto>>($"/api/audit?{query}");

    [Fact]
    public async Task Creating_a_record_writes_a_created_entry_with_actor_and_time()
    {
        var employee = await _api.CreateEmployeeAsync();

        var entry = Assert.Single((await AuditAsync($"entityType=Employee&entityId={employee.Id}")).Items);

        Assert.Equal(AuditAction.Created, entry.Action);
        Assert.Equal("Employee created", entry.Summary);
        Assert.Equal("auditor1", entry.Actor);
        Assert.Equal(factory.Time.GetUtcNow(), entry.OccurredAt);
        Assert.Equal(employee.EmployeeNumber, entry.Changes.GetProperty("EmployeeNumber").GetString());
    }

    [Fact]
    public async Task Every_status_change_of_a_claim_is_audited()
    {
        var submitted = await _api.SubmittedClaimAsync();
        await _api.ApproveAsync(submitted.Id);
        await _api.PayAsync(submitted.Id, "PAY-0007");

        var entries = await AuditAsync($"entityType=ExpenseClaim&entityId={submitted.Id}&action=Updated");

        Assert.Equal(
            ["Status changed from Approved to Paid", "Status changed from Submitted to Approved", "Status changed from Draft to Submitted"],
            entries.Items.Where(e => e.Summary.StartsWith("Status", StringComparison.Ordinal)).Select(e => e.Summary));
        var paid = entries.Items[0];
        Assert.Equal("Paid", paid.Changes.GetProperty("Status").GetProperty("to").GetString());
        Assert.Equal("PAY-0007", paid.Changes.GetProperty("PaymentReference").GetProperty("to").GetString());
    }

    [Fact]
    public async Task Approval_decision_is_audited_as_a_new_record()
    {
        var submitted = await _api.SubmittedClaimAsync();
        await _api.ApproveAsync(submitted.Id, "ok");

        var decisions = await AuditAsync("entityType=ClaimDecision&action=Created&actor=auditor1");

        Assert.Contains(decisions.Items, d => d.Changes.GetProperty("ClaimId").GetInt32() == submitted.Id);
    }

    [Fact]
    public async Task Removing_a_line_writes_a_deleted_entry()
    {
        var draft = await _api.DraftClaimAsync();
        var lineId = draft.Claim.Lines[0].Id;

        await _api.Client.DeleteAsync($"/api/claims/{draft.Claim.Id}/lines/{lineId}");

        var entry = Assert.Single((await AuditAsync($"entityType=ExpenseLine&entityId={lineId}&action=Deleted")).Items);
        Assert.Equal("ExpenseLine deleted", entry.Summary);
        Assert.Equal(draft.Claim.Id, entry.Changes.GetProperty("ClaimId").GetInt32());
    }

    [Fact]
    public async Task New_line_entry_has_the_real_claim_id()
    {
        var draft = await _api.DraftClaimAsync();
        var lineId = draft.Claim.Lines[0].Id;

        var entry = Assert.Single((await AuditAsync($"entityType=ExpenseLine&entityId={lineId}")).Items);

        Assert.Equal(draft.Claim.Id, entry.Changes.GetProperty("ClaimId").GetInt32());
    }

    [Fact]
    public async Task Requests_without_an_actor_header_are_recorded_as_anonymous()
    {
        var client = factory.CreateClient();
        var number = TestApi.UniqueCode("E");
        var employee = await (await client.PostJsonAsync("/api/employees", new CreateEmployeeRequest(number, "Employee", $"{number}@example.com", "Department A")))
            .ReadAsync<EmployeeDto>(HttpStatusCode.Created);

        var entry = Assert.Single((await AuditAsync($"entityType=Employee&entityId={employee.Id}")).Items);

        Assert.Equal("anonymous", entry.Actor);
    }

    [Fact]
    public async Task Rejected_requests_leave_no_audit_entries()
    {
        var before = (await AuditAsync("pageSize=1")).TotalCount;

        await _api.Client.PostJsonAsync("/api/employees", new CreateEmployeeRequest(null, null, null, null));
        await _api.Client.PostAsync("/api/claims/999999/submit", null);

        Assert.Equal(before, (await AuditAsync("pageSize=1")).TotalCount);
    }

    [Fact]
    public async Task Deactivation_is_summarised()
    {
        var employee = await _api.CreateEmployeeAsync();
        await _api.Client.PostAsync($"/api/employees/{employee.Id}/deactivate", null);

        var entries = await AuditAsync($"entityType=Employee&entityId={employee.Id}&action=Updated");

        Assert.Equal("Employee deactivated", Assert.Single(entries.Items).Summary);
    }

    [Fact]
    public async Task Audit_list_filters_by_date_and_pages_newest_first()
    {
        factory.Time.Advance(TimeSpan.FromDays(30));
        var day = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var first = await _api.CreateEmployeeAsync();
        factory.Time.Advance(TimeSpan.FromMinutes(5));
        var second = await _api.CreateEmployeeAsync();

        var page = await AuditAsync($"from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}&entityType=Employee&pageSize=1");

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(second.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), Assert.Single(page.Items).EntityId);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public async Task Audit_query_is_validated()
    {
        var problem = await (await _api.Client.GetAsync("/api/audit?from=2026-03-02&to=2026-03-01")).ProblemAsync(HttpStatusCode.BadRequest);

        Assert.NotEmpty(problem.FieldErrors("to"));
    }
}
