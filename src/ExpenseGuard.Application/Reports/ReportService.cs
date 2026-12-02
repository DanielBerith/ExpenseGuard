using ExpenseGuard.Application.Abstractions;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Reporting;
using Microsoft.EntityFrameworkCore;

namespace ExpenseGuard.Application.Reports;

public sealed record MonthlyTotalsQuery(
    int? Year = null,
    int? Month = null,
    int? EmployeeId = null,
    int? CategoryId = null,
    bool? IncludeSubmitted = null,
    int? Page = null,
    int? PageSize = null) : IPagedQuery;

public sealed record MonthlyTotalsResponse(
    int Year,
    int Month,
    IReadOnlyList<ClaimStatus> StatusesIncluded,
    PagedResult<MonthlyTotalRow> Rows,
    IReadOnlyList<EmployeeTotal> EmployeeTotals,
    IReadOnlyList<CategoryTotal> CategoryTotals,
    int LineCount,
    decimal GrandTotal);

public sealed class ReportService(IAppDbContext db, TimeProvider timeProvider, MonthlyTotalsCalculator calculator)
{
    private static readonly ClaimStatus[] DecidedStatuses = [ClaimStatus.Approved, ClaimStatus.Paid];
    private static readonly ClaimStatus[] DecidedAndPendingStatuses = [ClaimStatus.Submitted, ClaimStatus.Approved, ClaimStatus.Paid];

    public static ValidationResult Validate(MonthlyTotalsQuery query) => new ValidationBuilder()
        .Range(query.Year, "year", ReportingPeriod.MinYear, ReportingPeriod.MaxYear)
        .Range(query.Month, "month", 1, 12)
        .Must(query.Year is not null || query.Month is null, "year", "Required when month is given.")
        .Id(query.EmployeeId, "employeeId", required: false)
        .Id(query.CategoryId, "categoryId", required: false)
        .Paging(query)
        .Build();

    public async Task<MonthlyTotalsResponse> MonthlyTotalsAsync(MonthlyTotalsQuery query, CancellationToken cancellationToken)
    {
        Validate(query).ThrowIfInvalid();

        var today = timeProvider.Today();
        var period = query.Year is { } year
            ? new ReportingPeriod(year, query.Month ?? today.Month)
            : ReportingPeriod.Containing(today);
        var statuses = query.IncludeSubmitted == true ? DecidedAndPendingStatuses : DecidedStatuses;
        var first = period.FirstDay;
        var last = period.LastDay;

        var claims = db.Claims.AsNoTracking().Where(c => statuses.Contains(c.Status));
        if (query.EmployeeId is { } employeeId)
        {
            claims = claims.Where(c => c.EmployeeId == employeeId);
        }

        var lines = db.ExpenseLines.AsNoTracking().Where(l => l.ExpenseDate >= first && l.ExpenseDate <= last);
        if (query.CategoryId is { } categoryId)
        {
            lines = lines.Where(l => l.CategoryId == categoryId);
        }

        var items = await (
                from l in lines
                join c in claims on l.ClaimId equals c.Id
                join e in db.Employees on c.EmployeeId equals e.Id
                join cat in db.Categories on l.CategoryId equals cat.Id
                select new SpendItem(e.Id, e.EmployeeNumber, e.DisplayName, cat.Id, cat.Code, cat.Name, l.ExpenseDate, l.Amount))
            .ToListAsync(cancellationToken);

        var totals = calculator.Calculate(period, items);
        return new MonthlyTotalsResponse(
            period.Year,
            period.Month,
            statuses,
            totals.Rows.ToPagedResult(query),
            totals.Employees,
            totals.Categories,
            totals.LineCount,
            totals.GrandTotal);
    }
}
