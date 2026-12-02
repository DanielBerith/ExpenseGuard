using System.Net;
using ExpenseGuard.Application.Reports;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class MonthlyTotalsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly DateOnly MarchSecond = new(2026, 3, 2);
    private static readonly DateOnly FebruaryTwentieth = new(2026, 2, 20);
    private readonly TestApi _api = factory.Api();

    private Task<MonthlyTotalsResponse> ReportAsync(string query) =>
        _api.Client.GetOkAsync<MonthlyTotalsResponse>($"/api/reports/monthly-totals?{query}");

    private async Task<int> ClaimAsync(int employeeId, params (int CategoryId, decimal Amount, DateOnly Date)[] lines)
    {
        var claim = await _api.CreateClaimAsync(employeeId);
        foreach (var (categoryId, amount, date) in lines)
        {
            await _api.AddLineAsync(claim.Id, categoryId, amount, date);
        }

        return claim.Id;
    }

    private async Task<int> ClaimInStatusAsync(ClaimStatus status, int employeeId, params (int CategoryId, decimal Amount, DateOnly Date)[] lines)
    {
        var id = await ClaimAsync(employeeId, lines);
        if (status == ClaimStatus.Draft)
        {
            return id;
        }

        await (await _api.SubmitAsync(id)).ShouldHaveStatusAsync(HttpStatusCode.OK);
        if (status == ClaimStatus.Rejected)
        {
            await _api.RejectAsync(id, "Not allowed");
        }
        else if (status is ClaimStatus.Approved or ClaimStatus.Paid)
        {
            await _api.ApproveAsync(id);
            if (status == ClaimStatus.Paid)
            {
                await _api.PayAsync(id);
            }
        }

        return id;
    }

    [Fact]
    public async Task Totals_are_given_per_employee_and_category_for_approved_and_paid_claims()
    {
        var employee = await _api.CreateEmployeeAsync();
        var meals = await _api.CreateCategoryAsync();
        var travel = await _api.CreateCategoryAsync();
        await ClaimInStatusAsync(ClaimStatus.Approved, employee.Id, (meals.Id, 10m, MarchSecond), (travel.Id, 25m, MarchSecond));
        await ClaimInStatusAsync(ClaimStatus.Paid, employee.Id, (meals.Id, 15.5m, MarchSecond.AddDays(3)));
        await ClaimInStatusAsync(ClaimStatus.Submitted, employee.Id, (meals.Id, 100m, MarchSecond));
        await ClaimInStatusAsync(ClaimStatus.Rejected, employee.Id, (meals.Id, 200m, MarchSecond));
        await ClaimInStatusAsync(ClaimStatus.Draft, employee.Id, (meals.Id, 300m, MarchSecond));

        var report = await ReportAsync($"year=2026&month=3&employeeId={employee.Id}");

        Assert.Equal((2026, 3), (report.Year, report.Month));
        Assert.Equal([ClaimStatus.Approved, ClaimStatus.Paid], report.StatusesIncluded);
        Assert.Equal(2, report.Rows.TotalCount);
        var mealsRow = Assert.Single(report.Rows.Items, r => r.CategoryId == meals.Id);
        Assert.Equal((2, 25.5m), (mealsRow.LineCount, mealsRow.Total));
        Assert.Equal(25m, Assert.Single(report.Rows.Items, r => r.CategoryId == travel.Id).Total);
        Assert.Equal(50.5m, report.GrandTotal);
        Assert.Equal(3, report.LineCount);
        var employeeTotal = Assert.Single(report.EmployeeTotals);
        Assert.Equal((employee.Id, 50.5m), (employeeTotal.EmployeeId, employeeTotal.Total));
    }

    [Fact]
    public async Task Submitted_claims_can_be_included()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync();
        await ClaimInStatusAsync(ClaimStatus.Approved, employee.Id, (category.Id, 10m, MarchSecond));
        await ClaimInStatusAsync(ClaimStatus.Submitted, employee.Id, (category.Id, 5m, MarchSecond));

        var report = await ReportAsync($"year=2026&month=3&employeeId={employee.Id}&includeSubmitted=true");

        Assert.Equal(15m, report.GrandTotal);
        Assert.Contains(ClaimStatus.Submitted, report.StatusesIncluded);
    }

    [Fact]
    public async Task Lines_are_reported_in_the_month_of_their_expense_date()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync();
        await ClaimInStatusAsync(ClaimStatus.Approved, employee.Id, (category.Id, 10m, FebruaryTwentieth), (category.Id, 7m, MarchSecond));

        var february = await ReportAsync($"year=2026&month=2&employeeId={employee.Id}");
        var march = await ReportAsync($"year=2026&month=3&employeeId={employee.Id}");

        Assert.Equal(10m, february.GrandTotal);
        Assert.Equal(7m, march.GrandTotal);
    }

    [Fact]
    public async Task Report_can_be_limited_to_one_category()
    {
        var employee = await _api.CreateEmployeeAsync();
        var meals = await _api.CreateCategoryAsync();
        var travel = await _api.CreateCategoryAsync();
        await ClaimInStatusAsync(ClaimStatus.Approved, employee.Id, (meals.Id, 10m, MarchSecond), (travel.Id, 99m, MarchSecond));

        var report = await ReportAsync($"year=2026&month=3&employeeId={employee.Id}&categoryId={travel.Id}");

        Assert.Equal(99m, report.GrandTotal);
        Assert.Equal(travel.Id, Assert.Single(report.CategoryTotals).CategoryId);
    }

    [Fact]
    public async Task Report_covers_several_employees_with_subtotals()
    {
        var category = await _api.CreateCategoryAsync();
        var first = await _api.CreateEmployeeAsync();
        var second = await _api.CreateEmployeeAsync();
        await ClaimInStatusAsync(ClaimStatus.Approved, first.Id, (category.Id, 12m, MarchSecond));
        await ClaimInStatusAsync(ClaimStatus.Paid, second.Id, (category.Id, 8m, MarchSecond));

        var report = await ReportAsync($"year=2026&month=3&categoryId={category.Id}");

        Assert.Equal([12m, 8m], report.EmployeeTotals.OrderBy(e => e.EmployeeId).Select(e => e.Total));
        Assert.Equal(20m, Assert.Single(report.CategoryTotals).Total);
    }

    [Fact]
    public async Task Report_defaults_to_the_current_month()
    {
        var employee = await _api.CreateEmployeeAsync();
        var category = await _api.CreateCategoryAsync();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        await ClaimInStatusAsync(ClaimStatus.Approved, employee.Id, (category.Id, 4m, today));

        var report = await ReportAsync($"employeeId={employee.Id}");

        Assert.Equal((today.Year, today.Month), (report.Year, report.Month));
        Assert.Equal(4m, report.GrandTotal);
    }

    [Fact]
    public async Task Report_rows_are_paged_but_totals_cover_everything()
    {
        var employee = await _api.CreateEmployeeAsync();
        var lines = new List<(int, decimal, DateOnly)>();
        for (var i = 0; i < 3; i++)
        {
            lines.Add(((await _api.CreateCategoryAsync()).Id, 10m, MarchSecond));
        }

        await ClaimInStatusAsync(ClaimStatus.Approved, employee.Id, [.. lines]);

        var report = await ReportAsync($"year=2026&month=3&employeeId={employee.Id}&pageSize=2&page=2");

        Assert.Single(report.Rows.Items);
        Assert.Equal(3, report.Rows.TotalCount);
        Assert.Equal(30m, report.GrandTotal);
    }

    [Fact]
    public async Task Invalid_period_is_a_validation_error()
    {
        var problem = await (await _api.Client.GetAsync("/api/reports/monthly-totals?year=2026&month=13")).ProblemAsync(HttpStatusCode.BadRequest);

        Assert.NotEmpty(problem.FieldErrors("month"));
    }

    [Fact]
    public async Task Month_without_year_is_a_validation_error()
    {
        var problem = await (await _api.Client.GetAsync("/api/reports/monthly-totals?month=2")).ProblemAsync(HttpStatusCode.BadRequest);

        Assert.NotEmpty(problem.FieldErrors("year"));
    }
}
