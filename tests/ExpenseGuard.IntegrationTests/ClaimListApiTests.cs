using System.Net;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class ClaimListApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api();

    private Task<PagedResult<ClaimSummaryDto>> ListAsync(string query) =>
        _api.Client.GetOkAsync<PagedResult<ClaimSummaryDto>>($"/api/claims?{query}");

    private async Task<int> ClaimAsync(int employeeId, int categoryId, decimal amount, string title = "Test claim")
    {
        var claim = await _api.CreateClaimAsync(employeeId, title);
        await _api.AddLineAsync(claim.Id, categoryId, amount);
        return claim.Id;
    }

    [Fact]
    public async Task List_filters_by_employee_and_status()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync();
        var draft = await ClaimAsync(employee.Id, category.Id, 10m);
        var submitted = await ClaimAsync(employee.Id, category.Id, 20m);
        await _api.SubmitAsync(submitted);
        await ClaimAsync((await _api.CreateEmployeeAsync()).Id, category.Id, 30m);

        var all = await ListAsync($"employeeId={employee.Id}");
        var onlySubmitted = await ListAsync($"employeeId={employee.Id}&status=Submitted");

        Assert.Equal([submitted, draft], all.Items.Select(c => c.Id));
        var summary = Assert.Single(onlySubmitted.Items);
        Assert.Equal((submitted, ClaimStatus.Submitted, 20m, 1), (summary.Id, summary.Status, summary.Total, summary.LineCount));
        Assert.Equal(employee.EmployeeNumber, summary.EmployeeNumber);
        Assert.Equal(employee.DisplayName, summary.EmployeeName);
    }

    [Fact]
    public async Task List_searches_titles()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync();
        var marker = TestApi.UniqueCode("T");
        var match = await ClaimAsync(employee.Id, category.Id, 10m, $"Visit {marker} site");
        await ClaimAsync(employee.Id, category.Id, 10m, "Something else");

        var result = await ListAsync($"search={marker.ToLowerInvariant()}");

        Assert.Equal(match, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task List_filters_by_submission_date()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync();
        var early = await ClaimAsync(employee.Id, category.Id, 10m);
        var late = await ClaimAsync(employee.Id, category.Id, 10m);
        await ClaimAsync(employee.Id, category.Id, 10m);

        await _api.SubmitAsync(early);
        var earlyDay = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        factory.Time.Advance(TimeSpan.FromDays(3));
        await _api.SubmitAsync(late);
        var lateDay = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var onEarlyDay = await ListAsync($"employeeId={employee.Id}&submittedFrom={earlyDay:yyyy-MM-dd}&submittedTo={earlyDay:yyyy-MM-dd}");
        var fromLateDay = await ListAsync($"employeeId={employee.Id}&submittedFrom={lateDay:yyyy-MM-dd}");
        var anySubmission = await ListAsync($"employeeId={employee.Id}&submittedTo={lateDay:yyyy-MM-dd}");

        Assert.Equal(early, Assert.Single(onEarlyDay.Items).Id);
        Assert.Equal(late, Assert.Single(fromLateDay.Items).Id);
        Assert.Equal(2, anySubmission.TotalCount);
    }

    [Fact]
    public async Task List_filters_by_total_range()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync();
        await ClaimAsync(employee.Id, category.Id, 9.99m);
        var middle = await ClaimAsync(employee.Id, category.Id, 50m);
        await ClaimAsync(employee.Id, category.Id, 100.01m);

        var result = await ListAsync($"employeeId={employee.Id}&minTotal=10&maxTotal=100");

        Assert.Equal(middle, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task List_returns_newest_first_and_pages()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync();
        var ids = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add(await ClaimAsync(employee.Id, category.Id, 1m));
            factory.Time.Advance(TimeSpan.FromMinutes(1));
        }

        var page1 = await ListAsync($"employeeId={employee.Id}&pageSize=2&page=1");
        var page3 = await ListAsync($"employeeId={employee.Id}&pageSize=2&page=3");

        Assert.Equal([ids[4], ids[3]], page1.Items.Select(c => c.Id));
        Assert.Equal([ids[0]], page3.Items.Select(c => c.Id));
        Assert.Equal((5, 3, true, false), (page1.TotalCount, page1.TotalPages, page1.HasNextPage, page1.HasPreviousPage));
    }

    [Fact]
    public async Task Invalid_filters_return_field_errors()
    {
        var problem = await (await _api.Client.GetAsync("/api/claims?submittedFrom=2026-03-10&submittedTo=2026-03-01&minTotal=5&maxTotal=1"))
            .ProblemAsync(HttpStatusCode.BadRequest);

        Assert.NotEmpty(problem.FieldErrors("submittedTo"));
        Assert.NotEmpty(problem.FieldErrors("maxTotal"));
    }

    [Fact]
    public async Task Unknown_status_value_is_a_bad_request()
    {
        var response = await _api.Client.GetAsync("/api/claims?status=Archived");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
