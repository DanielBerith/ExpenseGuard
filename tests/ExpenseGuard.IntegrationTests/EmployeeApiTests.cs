using System.Net;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Application.Employees;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class EmployeeApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api();

    [Fact]
    public async Task Create_returns_201_with_location_and_normalised_values()
    {
        var response = await _api.Client.PostJsonAsync("/api/employees", new CreateEmployeeRequest(" e-901 ", "Employee 901", "USER901@Example.com", "Department A"));

        var employee = await response.ReadAsync<EmployeeDto>(HttpStatusCode.Created);
        Assert.Equal($"/api/employees/{employee.Id}", response.Headers.Location?.ToString());
        Assert.Equal("E-901", employee.EmployeeNumber);
        Assert.Equal("user901@example.com", employee.Email);
        Assert.True(employee.IsActive);
    }

    [Fact]
    public async Task Get_returns_the_employee()
    {
        var created = await _api.CreateEmployeeAsync();

        var employee = await _api.Client.GetOkAsync<EmployeeDto>($"/api/employees/{created.Id}");

        Assert.Equal(created, employee);
    }

    [Fact]
    public async Task Get_unknown_employee_returns_404_problem()
    {
        var problem = await (await _api.Client.GetAsync("/api/employees/999999")).ProblemAsync(HttpStatusCode.NotFound);

        Assert.Equal("Employee 999999 was not found.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Create_with_invalid_fields_returns_field_errors()
    {
        var response = await _api.Client.PostJsonAsync("/api/employees", new CreateEmployeeRequest("E 1", "", "not-an-email", null));

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(["Can only contain letters, digits and dashes."], problem.FieldErrors("employeeNumber"));
        Assert.Equal(["Required."], problem.FieldErrors("displayName"));
        Assert.Equal(["Must be a valid email address."], problem.FieldErrors("email"));
        Assert.Equal(["Required."], problem.FieldErrors("department"));
    }

    [Fact]
    public async Task Duplicate_employee_number_is_a_conflict_regardless_of_case()
    {
        var existing = await _api.CreateEmployeeAsync();

        var response = await _api.Client.PostJsonAsync("/api/employees", new CreateEmployeeRequest(existing.EmployeeNumber.ToLowerInvariant(), "Employee X", "other.x@example.com", "Department A"));

        var problem = await response.ProblemAsync(HttpStatusCode.Conflict);
        Assert.Contains(existing.EmployeeNumber, problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Duplicate_email_is_a_conflict()
    {
        var existing = await _api.CreateEmployeeAsync();

        var response = await _api.Client.PostJsonAsync("/api/employees", new CreateEmployeeRequest(TestApi.UniqueCode("E"), "Employee Y", existing.Email.ToUpperInvariant(), "Department A"));

        await response.ProblemAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Update_changes_the_details()
    {
        var employee = await _api.CreateEmployeeAsync();

        var response = await _api.Client.PutJsonAsync($"/api/employees/{employee.Id}", new UpdateEmployeeRequest("Employee Renamed", employee.Email, "Department B"));

        var updated = await response.ReadAsync<EmployeeDto>();
        Assert.Equal("Employee Renamed", updated.DisplayName);
        Assert.Equal("Department B", updated.Department);
        Assert.Equal(employee.EmployeeNumber, updated.EmployeeNumber);
    }

    [Fact]
    public async Task Update_to_an_email_used_by_someone_else_is_a_conflict()
    {
        var first = await _api.CreateEmployeeAsync();
        var second = await _api.CreateEmployeeAsync();

        var response = await _api.Client.PutJsonAsync($"/api/employees/{second.Id}", new UpdateEmployeeRequest(second.DisplayName, first.Email, second.Department));

        await response.ProblemAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Update_unknown_employee_returns_404()
    {
        var response = await _api.Client.PutJsonAsync("/api/employees/999999", new UpdateEmployeeRequest("Employee", "user999@example.com", "Department A"));

        await response.ProblemAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deactivate_and_activate_toggle_the_flag()
    {
        var employee = await _api.CreateEmployeeAsync();

        var inactive = await (await _api.Client.PostAsync($"/api/employees/{employee.Id}/deactivate", null)).ReadAsync<EmployeeDto>();
        var active = await (await _api.Client.PostAsync($"/api/employees/{employee.Id}/activate", null)).ReadAsync<EmployeeDto>();

        Assert.False(inactive.IsActive);
        Assert.True(active.IsActive);
    }

    [Fact]
    public async Task Deactivating_twice_breaks_a_business_rule()
    {
        var employee = await _api.CreateEmployeeAsync();
        await _api.Client.PostAsync($"/api/employees/{employee.Id}/deactivate", null);

        var problem = await (await _api.Client.PostAsync($"/api/employees/{employee.Id}/deactivate", null)).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("employee_already_inactive", problem.Code());
    }

    [Fact]
    public async Task List_filters_by_department_and_active_flag()
    {
        var department = $"Department {TestApi.UniqueCode("D")}";
        var active = await _api.CreateEmployeeAsync(department);
        var inactive = await _api.CreateEmployeeAsync(department);
        await _api.CreateEmployeeAsync();
        await _api.Client.PostAsync($"/api/employees/{inactive.Id}/deactivate", null);

        var all = await _api.Client.GetOkAsync<PagedResult<EmployeeDto>>($"/api/employees?department={Uri.EscapeDataString(department.ToLowerInvariant())}");
        var onlyActive = await _api.Client.GetOkAsync<PagedResult<EmployeeDto>>($"/api/employees?department={Uri.EscapeDataString(department)}&isActive=true");

        Assert.Equal(2, all.TotalCount);
        Assert.Equal(active.Id, Assert.Single(onlyActive.Items).Id);
    }

    [Fact]
    public async Task Search_treats_wildcards_literally()
    {
        var department = $"Department {TestApi.UniqueCode("D")}";
        var match = await _api.CreateEmployeeAsync(department, "Employee 100% match");
        await _api.CreateEmployeeAsync(department, "Employee 1000 other");

        var result = await _api.Client.GetOkAsync<PagedResult<EmployeeDto>>($"/api/employees?department={Uri.EscapeDataString(department)}&search={Uri.EscapeDataString("100%")}");

        Assert.Equal(match.Id, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task List_pages_in_employee_number_order()
    {
        var department = $"Department {TestApi.UniqueCode("D")}";
        for (var i = 0; i < 5; i++)
        {
            await _api.CreateEmployeeAsync(department);
        }

        var url = $"/api/employees?department={Uri.EscapeDataString(department)}&pageSize=2";
        var first = await _api.Client.GetOkAsync<PagedResult<EmployeeDto>>($"{url}&page=1");
        var third = await _api.Client.GetOkAsync<PagedResult<EmployeeDto>>($"{url}&page=3");

        Assert.Equal(5, first.TotalCount);
        Assert.Equal(2, first.Items.Count);
        Assert.Single(third.Items);
        Assert.True(string.CompareOrdinal(first.Items[0].EmployeeNumber, first.Items[1].EmployeeNumber) < 0);
    }

    [Fact]
    public async Task List_rejects_invalid_paging()
    {
        var problem = await (await _api.Client.GetAsync("/api/employees?page=0&pageSize=1000")).ProblemAsync(HttpStatusCode.BadRequest);

        Assert.NotEmpty(problem.FieldErrors("page"));
        Assert.NotEmpty(problem.FieldErrors("pageSize"));
    }
}
