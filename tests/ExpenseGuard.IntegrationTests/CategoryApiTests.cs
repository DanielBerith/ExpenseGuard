using System.Net;
using ExpenseGuard.Application.Categories;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class CategoryApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api();

    private Task<HttpResponseMessage> PostCategoryAsync(CategoryKind kind, decimal? max, decimal? daily, decimal? receipt, decimal? rate, string? code = null) =>
        _api.Client.PostJsonAsync("/api/categories", new CreateCategoryRequest(code ?? TestApi.UniqueCode("C"), "Category", kind, max, daily, receipt, rate));

    [Fact]
    public async Task Create_standard_category_returns_its_policy()
    {
        var response = await PostCategoryAsync(CategoryKind.Standard, 60m, 100m, 25m, null, "meals-x1");

        var category = await response.ReadAsync<CategoryDto>(HttpStatusCode.Created);
        Assert.Equal("MEALS-X1", category.Code);
        Assert.Equal(new PolicyDto(60m, 100m, 25m, null), category.Policy);
        Assert.True(category.IsActive);
        Assert.Equal($"/api/categories/{category.Id}", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Create_mileage_category_keeps_the_rate()
    {
        var category = await _api.CreateCategoryAsync(kind: CategoryKind.Mileage, mileageRatePerKm: 0.4512m);

        Assert.Equal(CategoryKind.Mileage, category.Kind);
        Assert.Equal(0.4512m, category.Policy.MileageRatePerKm);
    }

    [Fact]
    public async Task Mileage_category_without_a_rate_breaks_a_business_rule()
    {
        var problem = await (await PostCategoryAsync(CategoryKind.Mileage, null, null, null, null)).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("invalid_policy", problem.Code());
    }

    [Fact]
    public async Task Standard_category_with_a_mileage_rate_breaks_a_business_rule()
    {
        var problem = await (await PostCategoryAsync(CategoryKind.Standard, null, null, null, 0.45m)).ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("Only mileage categories can have a mileage rate.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Maximum_per_line_above_daily_limit_breaks_a_business_rule()
    {
        await (await PostCategoryAsync(CategoryKind.Standard, 200m, 100m, null, null)).ProblemAsync(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Invalid_values_return_field_errors()
    {
        var response = await _api.Client.PostJsonAsync("/api/categories", new CreateCategoryRequest("X", null, null, -1m, 10.123m, -5m, null));

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest);
        Assert.NotEmpty(problem.FieldErrors("code"));
        Assert.NotEmpty(problem.FieldErrors("name"));
        Assert.NotEmpty(problem.FieldErrors("kind"));
        Assert.NotEmpty(problem.FieldErrors("maxPerLine"));
        Assert.NotEmpty(problem.FieldErrors("dailyLimit"));
        Assert.NotEmpty(problem.FieldErrors("receiptRequiredAbove"));
    }

    [Fact]
    public async Task Duplicate_code_is_a_conflict_regardless_of_case()
    {
        var code = TestApi.UniqueCode("C");
        await (await PostCategoryAsync(CategoryKind.Standard, null, null, null, null, code)).ShouldHaveStatusAsync(HttpStatusCode.Created);

        await (await PostCategoryAsync(CategoryKind.Standard, null, null, null, null, code.ToLowerInvariant())).ProblemAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Update_changes_name_and_policy()
    {
        var category = await _api.CreateCategoryAsync(maxPerLine: 60m);

        var response = await _api.Client.PutJsonAsync($"/api/categories/{category.Id}", new UpdateCategoryRequest("Renamed", 80m, 150m, 10m, null));

        var updated = await response.ReadAsync<CategoryDto>();
        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(new PolicyDto(80m, 150m, 10m, null), updated.Policy);
    }

    [Fact]
    public async Task Update_cannot_remove_the_mileage_rate()
    {
        var category = await _api.CreateCategoryAsync(kind: CategoryKind.Mileage, mileageRatePerKm: 0.45m);

        var response = await _api.Client.PutJsonAsync($"/api/categories/{category.Id}", new UpdateCategoryRequest("Mileage", null, null, null, null));

        await response.ProblemAsync(HttpStatusCode.UnprocessableEntity);
        Assert.Equal(0.45m, (await _api.Client.GetOkAsync<CategoryDto>($"/api/categories/{category.Id}")).Policy.MileageRatePerKm);
    }

    [Fact]
    public async Task Deactivated_category_cannot_be_used_on_new_lines()
    {
        var draft = await _api.DraftClaimAsync();
        await (await _api.Client.PostAsync($"/api/categories/{draft.Category.Id}/deactivate", null)).ShouldHaveStatusAsync(HttpStatusCode.OK);

        var problem = await (await _api.PostLineAsync(draft.Claim.Id, new LineRequest(draft.Category.Id, TestApi.Yesterday, "Lunch", 5m, null, true)))
            .ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("category_inactive", problem.Code());
    }

    [Fact]
    public async Task Reactivated_category_can_be_used_again()
    {
        var draft = await _api.DraftClaimAsync();
        await _api.Client.PostAsync($"/api/categories/{draft.Category.Id}/deactivate", null);
        await _api.Client.PostAsync($"/api/categories/{draft.Category.Id}/activate", null);

        await _api.AddLineAsync(draft.Claim.Id, draft.Category.Id, 5m);
    }

    [Fact]
    public async Task List_filters_by_kind_active_flag_and_search()
    {
        var name = $"Filter {TestApi.UniqueCode("N")}";
        var standard = await _api.CreateCategoryAsync(name: $"{name} standard");
        var mileage = await _api.CreateCategoryAsync(kind: CategoryKind.Mileage, mileageRatePerKm: 0.3m, name: $"{name} mileage");
        var inactive = await _api.CreateCategoryAsync(name: $"{name} inactive");
        await _api.Client.PostAsync($"/api/categories/{inactive.Id}/deactivate", null);

        var search = Uri.EscapeDataString(name);
        var all = await _api.Client.GetOkAsync<PagedResult<CategoryDto>>($"/api/categories?search={search}");
        var mileageOnly = await _api.Client.GetOkAsync<PagedResult<CategoryDto>>($"/api/categories?search={search}&kind=Mileage");
        var activeOnly = await _api.Client.GetOkAsync<PagedResult<CategoryDto>>($"/api/categories?search={search}&isActive=true");

        Assert.Equal(3, all.TotalCount);
        Assert.Equal(mileage.Id, Assert.Single(mileageOnly.Items).Id);
        Assert.Equal([standard.Id, mileage.Id], activeOnly.Items.Select(c => c.Id).Order());
    }

    [Fact]
    public async Task Get_unknown_category_returns_404()
    {
        await (await _api.Client.GetAsync("/api/categories/424242")).ProblemAsync(HttpStatusCode.NotFound);
    }
}
