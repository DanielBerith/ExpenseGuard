using System.Net;
using System.Text;
using ExpenseGuard.IntegrationTests.Infrastructure;

namespace ExpenseGuard.IntegrationTests;

public class ProblemDetailsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Unknown_route_returns_404()
    {
        var response = await _client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Malformed_json_returns_400()
    {
        using var content = new StringContent("{ \"employeeNumber\": ", Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/api/employees", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Non_numeric_id_does_not_match_a_route()
    {
        var response = await _client.GetAsync("/api/claims/abc");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Validation_problem_uses_the_standard_shape()
    {
        var response = await _client.PostJsonAsync("/api/claims", new { title = "" });

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.Equal("One or more validation errors occurred.", problem.GetProperty("title").GetString());
        Assert.True(problem.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task Open_api_document_is_served()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        await response.ShouldHaveStatusAsync(HttpStatusCode.OK);
        Assert.Contains("/api/claims/{id}/submit", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
