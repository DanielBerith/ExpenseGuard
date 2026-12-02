using ExpenseGuard.Application.Claims;

namespace ExpenseGuard.Api.Endpoints;

public static class ClaimEndpoints
{
    public static IEndpointRouteBuilder MapClaimEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/claims").WithTags("Claims");

        group.MapGet("/", ([AsParameters] ClaimQuery query, ClaimService service, CancellationToken ct) =>
            service.ListAsync(query, ct));

        group.MapGet("/{id:int}", (int id, ClaimService service, CancellationToken ct) =>
            service.GetAsync(id, ct));

        group.MapPost("/", async (CreateClaimRequest request, ClaimService service, CancellationToken ct) =>
        {
            var claim = await service.CreateAsync(request, ct);
            return TypedResults.Created($"/api/claims/{claim.Id}", claim);
        });

        group.MapPut("/{id:int}", (int id, UpdateClaimRequest request, ClaimService service, CancellationToken ct) =>
            service.UpdateAsync(id, request, ct));

        group.MapDelete("/{id:int}", async (int id, ClaimService service, CancellationToken ct) =>
        {
            await service.DeleteAsync(id, ct);
            return TypedResults.NoContent();
        });

        group.MapPost("/{id:int}/lines", async (int id, LineRequest request, ClaimService service, CancellationToken ct) =>
        {
            var line = await service.AddLineAsync(id, request, ct);
            return TypedResults.Created($"/api/claims/{id}/lines/{line.Id}", line);
        });

        group.MapPut("/{id:int}/lines/{lineId:int}", (int id, int lineId, LineRequest request, ClaimService service, CancellationToken ct) =>
            service.UpdateLineAsync(id, lineId, request, ct));

        group.MapDelete("/{id:int}/lines/{lineId:int}", async (int id, int lineId, ClaimService service, CancellationToken ct) =>
        {
            await service.RemoveLineAsync(id, lineId, ct);
            return TypedResults.NoContent();
        });

        group.MapGet("/{id:int}/policy-check", (int id, ClaimService service, CancellationToken ct) =>
            service.CheckPolicyAsync(id, ct));

        group.MapPost("/{id:int}/submit", (int id, ClaimService service, CancellationToken ct) =>
            service.SubmitAsync(id, ct));

        group.MapPost("/{id:int}/approve", (int id, ApproveClaimRequest? request, ClaimService service, CancellationToken ct) =>
            service.ApproveAsync(id, request, ct));

        group.MapPost("/{id:int}/reject", (int id, RejectClaimRequest request, ClaimService service, CancellationToken ct) =>
            service.RejectAsync(id, request, ct));

        group.MapPost("/{id:int}/pay", (int id, PayClaimRequest? request, ClaimService service, CancellationToken ct) =>
            service.PayAsync(id, request, ct));

        return app;
    }
}
