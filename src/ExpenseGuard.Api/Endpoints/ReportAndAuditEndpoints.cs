using ExpenseGuard.Application.Audit;
using ExpenseGuard.Application.Reports;

namespace ExpenseGuard.Api.Endpoints;

public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/reports")
            .WithTags("Reports")
            .MapGet("/monthly-totals", ([AsParameters] MonthlyTotalsQuery query, ReportService service, CancellationToken ct) =>
                service.MonthlyTotalsAsync(query, ct));

        return app;
    }
}

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/audit")
            .WithTags("Audit")
            .MapGet("/", ([AsParameters] AuditQuery query, AuditService service, CancellationToken ct) =>
                service.ListAsync(query, ct));

        return app;
    }
}
