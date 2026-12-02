using System.Net;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class ClaimLineApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api();

    [Fact]
    public async Task Adding_a_line_returns_it_and_updates_the_total()
    {
        var draft = await _api.DraftClaimAsync(amount: 10m);

        var response = await _api.PostLineAsync(draft.Claim.Id, new LineRequest(draft.Category.Id, TestApi.Yesterday, "Lunch", 12.35m, null, false));

        var line = await response.ReadAsync<ExpenseLineDto>(HttpStatusCode.Created);
        Assert.Equal($"/api/claims/{draft.Claim.Id}/lines/{line.Id}", response.Headers.Location?.ToString());
        Assert.Equal(12.35m, line.Amount);
        Assert.False(line.HasReceipt);
        Assert.Equal(draft.Category.Code, line.CategoryCode);
        Assert.Equal(22.35m, (await _api.GetClaimAsync(draft.Claim.Id)).Total);
    }

    [Fact]
    public async Task Mileage_line_amount_is_calculated_from_the_rate()
    {
        var draft = await _api.DraftClaimAsync(amount: 10m);
        var mileage = await _api.CreateCategoryAsync(kind: CategoryKind.Mileage, mileageRatePerKm: 0.45m);

        var line = await _api.AddLineAsync(draft.Claim.Id, mileage.Id, null, distanceKm: 35.5m, receipt: false);

        Assert.Equal(15.98m, line.Amount);
        Assert.Equal(35.5m, line.DistanceKm);
        Assert.Equal(0.45m, line.MileageRatePerKm);
        Assert.Equal(25.98m, (await _api.GetClaimAsync(draft.Claim.Id)).Total);
    }

    [Fact]
    public async Task Mileage_line_with_an_amount_breaks_a_business_rule()
    {
        var draft = await _api.DraftClaimAsync();
        var mileage = await _api.CreateCategoryAsync(kind: CategoryKind.Mileage, mileageRatePerKm: 0.45m);

        var problem = await (await _api.PostLineAsync(draft.Claim.Id, new LineRequest(mileage.Id, TestApi.Yesterday, "Trip", 20m, null, false)))
            .ProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("mileage_amount_not_allowed", problem.Code());
    }

    [Fact]
    public async Task Updating_a_line_replaces_its_values()
    {
        var draft = await _api.DraftClaimAsync(amount: 10m);
        var lineId = draft.Claim.Lines[0].Id;
        var date = TestApi.Yesterday.AddDays(-3);

        var response = await _api.Client.PutJsonAsync($"/api/claims/{draft.Claim.Id}/lines/{lineId}", new LineRequest(draft.Category.Id, date, "Taxi", 31m, null, false));

        var line = await response.ReadAsync<ExpenseLineDto>();
        Assert.Equal((lineId, 31m, "Taxi", date, false), (line.Id, line.Amount, line.Description, line.ExpenseDate, line.HasReceipt));
        Assert.Equal(31m, (await _api.GetClaimAsync(draft.Claim.Id)).Total);
    }

    [Fact]
    public async Task Removing_a_line_updates_the_total()
    {
        var draft = await _api.DraftClaimAsync(amount: 10m);
        var extra = await _api.AddLineAsync(draft.Claim.Id, draft.Category.Id, 5m);

        await (await _api.Client.DeleteAsync($"/api/claims/{draft.Claim.Id}/lines/{extra.Id}")).ShouldHaveStatusAsync(HttpStatusCode.NoContent);

        var claim = await _api.GetClaimAsync(draft.Claim.Id);
        Assert.Single(claim.Lines);
        Assert.Equal(10m, claim.Total);
    }

    [Fact]
    public async Task Unknown_line_returns_404_for_update_and_delete()
    {
        var draft = await _api.DraftClaimAsync();
        var request = new LineRequest(draft.Category.Id, TestApi.Yesterday, "Taxi", 5m, null, true);

        await (await _api.Client.PutJsonAsync($"/api/claims/{draft.Claim.Id}/lines/999999", request)).ProblemAsync(HttpStatusCode.NotFound);
        await (await _api.Client.DeleteAsync($"/api/claims/{draft.Claim.Id}/lines/999999")).ProblemAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Line_of_another_claim_is_not_found()
    {
        var first = await _api.DraftClaimAsync();
        var second = await _api.DraftClaimAsync();

        await (await _api.Client.DeleteAsync($"/api/claims/{second.Claim.Id}/lines/{first.Claim.Lines[0].Id}")).ProblemAsync(HttpStatusCode.NotFound);
        Assert.Single((await _api.GetClaimAsync(first.Claim.Id)).Lines);
    }

    [Fact]
    public async Task Unknown_category_returns_404()
    {
        var draft = await _api.DraftClaimAsync();

        await (await _api.PostLineAsync(draft.Claim.Id, new LineRequest(555555, TestApi.Yesterday, "Lunch", 5m, null, true))).ProblemAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Line_on_an_unknown_claim_returns_404()
    {
        var category = await _api.CreateCategoryAsync();

        await (await _api.PostLineAsync(777777, new LineRequest(category.Id, TestApi.Yesterday, "Lunch", 5m, null, true))).ProblemAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Line_with_amount_and_distance_is_a_validation_error()
    {
        var draft = await _api.DraftClaimAsync();

        var problem = await (await _api.PostLineAsync(draft.Claim.Id, new LineRequest(draft.Category.Id, TestApi.Yesterday, "Trip", 5m, 10m, true)))
            .ProblemAsync(HttpStatusCode.BadRequest);

        Assert.Equal(["Give either an amount or a distance, not both."], problem.FieldErrors("amount"));
    }

    [Fact]
    public async Task Line_with_missing_fields_lists_each_error()
    {
        var draft = await _api.DraftClaimAsync();

        var problem = await (await _api.PostLineAsync(draft.Claim.Id, new LineRequest(null, null, " ", null, null, null)))
            .ProblemAsync(HttpStatusCode.BadRequest);

        Assert.NotEmpty(problem.FieldErrors("categoryId"));
        Assert.NotEmpty(problem.FieldErrors("expenseDate"));
        Assert.NotEmpty(problem.FieldErrors("description"));
        Assert.NotEmpty(problem.FieldErrors("amount"));
    }

    [Fact]
    public async Task Lines_are_returned_in_date_order()
    {
        var draft = await _api.DraftClaimAsync(date: TestApi.Yesterday);
        await _api.AddLineAsync(draft.Claim.Id, draft.Category.Id, 1m, TestApi.Yesterday.AddDays(-5));
        await _api.AddLineAsync(draft.Claim.Id, draft.Category.Id, 2m, TestApi.Yesterday.AddDays(-2));

        var claim = await _api.GetClaimAsync(draft.Claim.Id);

        Assert.Equal(claim.Lines.Select(l => l.ExpenseDate).Order(), claim.Lines.Select(l => l.ExpenseDate));
    }
}
