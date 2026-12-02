using ExpenseGuard.Application.Categories;

namespace ExpenseGuard.Api.Endpoints;

public static class CategoryEndpoints
{
    public static IEndpointRouteBuilder MapCategoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/categories").WithTags("Categories");

        group.MapGet("/", ([AsParameters] CategoryQuery query, CategoryService service, CancellationToken ct) =>
            service.ListAsync(query, ct));

        group.MapGet("/{id:int}", (int id, CategoryService service, CancellationToken ct) =>
            service.GetAsync(id, ct));

        group.MapPost("/", async (CreateCategoryRequest request, CategoryService service, CancellationToken ct) =>
        {
            var category = await service.CreateAsync(request, ct);
            return TypedResults.Created($"/api/categories/{category.Id}", category);
        });

        group.MapPut("/{id:int}", (int id, UpdateCategoryRequest request, CategoryService service, CancellationToken ct) =>
            service.UpdateAsync(id, request, ct));

        group.MapPost("/{id:int}/deactivate", (int id, CategoryService service, CancellationToken ct) =>
            service.DeactivateAsync(id, ct));

        group.MapPost("/{id:int}/activate", (int id, CategoryService service, CancellationToken ct) =>
            service.ActivateAsync(id, ct));

        return app;
    }
}
