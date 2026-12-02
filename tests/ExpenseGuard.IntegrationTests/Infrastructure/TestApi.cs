using System.Net;
using ExpenseGuard.Application.Categories;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Application.Employees;
using ExpenseGuard.Domain.Categories;

namespace ExpenseGuard.IntegrationTests.Infrastructure;

/// <summary>Typed calls to the API for arranging test data.</summary>
public sealed class TestApi(HttpClient client)
{
    public static readonly DateOnly Yesterday = DateOnly.FromDateTime(ApiFactory.StartTime.UtcDateTime).AddDays(-1);

    public HttpClient Client { get; } = client;

    public static string UniqueCode(string prefix) => $"{prefix}{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

    public async Task<EmployeeDto> CreateEmployeeAsync(string? department = null, string? displayName = null)
    {
        var number = UniqueCode("E");
        var request = new CreateEmployeeRequest(
            number,
            displayName ?? $"Employee {number}",
            $"{number.ToLowerInvariant()}@example.com",
            department ?? "Department A");
        return await (await Client.PostJsonAsync("/api/employees", request)).ReadAsync<EmployeeDto>(HttpStatusCode.Created);
    }

    public async Task<CategoryDto> CreateCategoryAsync(
        decimal? maxPerLine = null,
        decimal? dailyLimit = null,
        decimal? receiptRequiredAbove = null,
        CategoryKind kind = CategoryKind.Standard,
        decimal? mileageRatePerKm = null,
        string? name = null)
    {
        var code = UniqueCode("C");
        var request = new CreateCategoryRequest(code, name ?? $"Category {code}", kind, maxPerLine, dailyLimit, receiptRequiredAbove, mileageRatePerKm);
        return await (await Client.PostJsonAsync("/api/categories", request)).ReadAsync<CategoryDto>(HttpStatusCode.Created);
    }

    public async Task<ClaimDetailDto> CreateClaimAsync(int employeeId, string title = "Test claim") =>
        await (await Client.PostJsonAsync("/api/claims", new CreateClaimRequest(employeeId, title))).ReadAsync<ClaimDetailDto>(HttpStatusCode.Created);

    public Task<HttpResponseMessage> PostLineAsync(int claimId, LineRequest line) =>
        Client.PostJsonAsync($"/api/claims/{claimId}/lines", line);

    public async Task<ExpenseLineDto> AddLineAsync(
        int claimId,
        int categoryId,
        decimal? amount,
        DateOnly? date = null,
        bool receipt = true,
        decimal? distanceKm = null,
        string description = "Expense") =>
        await (await PostLineAsync(claimId, new LineRequest(categoryId, date ?? Yesterday, description, amount, distanceKm, receipt)))
            .ReadAsync<ExpenseLineDto>(HttpStatusCode.Created);

    public Task<ClaimDetailDto> GetClaimAsync(int claimId) => Client.GetOkAsync<ClaimDetailDto>($"/api/claims/{claimId}");

    public Task<HttpResponseMessage> SubmitAsync(int claimId) => Client.PostAsync($"/api/claims/{claimId}/submit", null);

    public Task<HttpResponseMessage> ApproveAsync(int claimId, string? comment = null) =>
        Client.PostJsonAsync($"/api/claims/{claimId}/approve", new ApproveClaimRequest(comment));

    public Task<HttpResponseMessage> RejectAsync(int claimId, string? reason) =>
        Client.PostJsonAsync($"/api/claims/{claimId}/reject", new RejectClaimRequest(reason));

    public Task<HttpResponseMessage> PayAsync(int claimId, string? reference = null) =>
        Client.PostJsonAsync($"/api/claims/{claimId}/pay", new PayClaimRequest(reference));

    /// <summary>A new employee, an unrestricted category and a draft claim with one line.</summary>
    public async Task<DraftClaim> DraftClaimAsync(decimal amount = 20m, DateOnly? date = null, string title = "Test claim")
    {
        var employee = await CreateEmployeeAsync();
        var category = await CreateCategoryAsync();
        var claim = await CreateClaimAsync(employee.Id, title);
        await AddLineAsync(claim.Id, category.Id, amount, date);
        return new DraftClaim(employee, category, await GetClaimAsync(claim.Id));
    }

    public async Task<ClaimDetailDto> SubmittedClaimAsync(decimal amount = 20m)
    {
        var draft = await DraftClaimAsync(amount);
        return await (await SubmitAsync(draft.Claim.Id)).ReadAsync<ClaimDetailDto>();
    }

    public async Task<ClaimDetailDto> ApprovedClaimAsync(decimal amount = 20m)
    {
        var submitted = await SubmittedClaimAsync(amount);
        return await (await ApproveAsync(submitted.Id)).ReadAsync<ClaimDetailDto>();
    }
}

public sealed record DraftClaim(EmployeeDto Employee, CategoryDto Category, ClaimDetailDto Claim);
