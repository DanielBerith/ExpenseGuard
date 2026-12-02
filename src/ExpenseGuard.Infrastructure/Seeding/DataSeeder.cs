using ExpenseGuard.Application.Categories;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Application.Employees;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ExpenseGuard.Infrastructure.Seeding;

/// <summary>
/// Creates sample data through the application services, so every seeded record passed the same
/// rules as data entered through the API. Dates are relative to today so the monthly report has data.
/// </summary>
public sealed partial class DataSeeder(
    AppDbContext db,
    EmployeeService employees,
    CategoryService categories,
    ClaimService claims,
    TimeProvider timeProvider,
    ILogger<DataSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await db.Employees.AnyAsync(cancellationToken))
        {
            LogSkipped();
            return;
        }

        var today = timeProvider.Today();
        var previousMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);

        var employee1 = await employees.CreateAsync(new("E001", "Employee 001", "user1@example.com", "Department A"), cancellationToken);
        var employee2 = await employees.CreateAsync(new("E002", "Employee 002", "user2@example.com", "Department A"), cancellationToken);
        var employee3 = await employees.CreateAsync(new("E003", "Employee 003", "user3@example.com", "Department B"), cancellationToken);
        var employee4 = await employees.CreateAsync(new("E004", "Employee 004", "user4@example.com", "Department B"), cancellationToken);

        var meals = await categories.CreateAsync(new("MEALS", "Meals", CategoryKind.Standard, 60m, 100m, 25m, null), cancellationToken);
        var transport = await categories.CreateAsync(new("TRANSPORT", "Public transport", CategoryKind.Standard, 500m, null, 50m, null), cancellationToken);
        var lodging = await categories.CreateAsync(new("LODGING", "Accommodation", CategoryKind.Standard, 250m, 250m, 0m, null), cancellationToken);
        var mileage = await categories.CreateAsync(new("MILEAGE", "Mileage", CategoryKind.Mileage, 300m, null, null, 0.45m), cancellationToken);
        var supplies = await categories.CreateAsync(new("SUPPLIES", "Office supplies", CategoryKind.Standard, 100m, null, 20m, null), cancellationToken);
        var gifts = await categories.CreateAsync(new("GIFTS", "Gifts", CategoryKind.Standard, 50m, null, 0m, null), cancellationToken);

        // Paid: submitted, approved and paid last month.
        var paid = await CreateClaimAsync(employee1.Id, "Site visit to Sample Property 1", cancellationToken,
            Line(lodging.Id, previousMonth.AddDays(2), "Hotel, one night", 180m, true),
            Line(meals.Id, previousMonth.AddDays(2), "Dinner", 45m, true),
            Mileage(mileage.Id, previousMonth.AddDays(2), "Return trip to site", 120m));
        await claims.SubmitAsync(paid, cancellationToken);
        await claims.ApproveAsync(paid, new ApproveClaimRequest("Within policy."), cancellationToken);
        await claims.PayAsync(paid, new PayClaimRequest("PAY-0001"), cancellationToken);

        // Approved and waiting for payment. Its accommodation counts towards later daily limits.
        var approved = await CreateClaimAsync(employee2.Id, "Training course", cancellationToken,
            Line(lodging.Id, previousMonth.AddDays(5), "Hotel, one night", 180m, true),
            Line(transport.Id, previousMonth.AddDays(5), "Train tickets", 64.50m, true),
            Line(supplies.Id, previousMonth.AddDays(6), "Course notebook", 12m, false));
        await claims.SubmitAsync(approved, cancellationToken);
        await claims.ApproveAsync(approved, null, cancellationToken);

        // Rejected with a reason.
        var rejected = await CreateClaimAsync(employee3.Id, "Team lunch", cancellationToken,
            Line(meals.Id, previousMonth.AddDays(9), "Lunch with Supplier A", 55m, true));
        await claims.SubmitAsync(rejected, cancellationToken);
        await claims.RejectAsync(rejected, new RejectClaimRequest("Supplier meals are paid by the supplier budget."), cancellationToken);

        // Submitted and waiting for a decision.
        var submitted = await CreateClaimAsync(employee1.Id, "Office supplies", cancellationToken,
            Line(supplies.Id, today, "Printer paper", 18.40m, false),
            Mileage(mileage.Id, today, "Trip to Supplier B", 35.5m));
        await claims.SubmitAsync(submitted, cancellationToken);

        // Draft that passes every policy check.
        await CreateClaimAsync(employee2.Id, "Client meeting", cancellationToken,
            Line(meals.Id, today, "Coffee", 8.20m, false),
            Line(transport.Id, today, "Bus fare", 4.80m, false));

        // Draft that breaks the per-line maximum, the receipt rule, the daily limit and the date rule.
        await CreateClaimAsync(employee3.Id, "Conference week", cancellationToken,
            Line(meals.Id, previousMonth.AddDays(14), "Conference dinner", 75m, true),
            Line(meals.Id, previousMonth.AddDays(14), "Lunch", 40m, false),
            Line(transport.Id, today.AddDays(5), "Taxi booked in advance", 30m, false));

        // Draft whose accommodation breaks the daily limit together with the approved claim,
        // and which uses a category that is deactivated afterwards.
        await CreateClaimAsync(employee2.Id, "Second night", cancellationToken,
            Line(lodging.Id, previousMonth.AddDays(5), "Hotel upgrade", 120m, true),
            Line(gifts.Id, previousMonth.AddDays(5), "Thank-you gift", 20m, true));

        await categories.DeactivateAsync(gifts.Id, cancellationToken);
        await employees.DeactivateAsync(employee4.Id, cancellationToken);

        LogSeeded();
    }

    private static LineRequest Line(int categoryId, DateOnly date, string description, decimal amount, bool hasReceipt) =>
        new(categoryId, date, description, amount, null, hasReceipt);

    private static LineRequest Mileage(int categoryId, DateOnly date, string description, decimal distanceKm) =>
        new(categoryId, date, description, null, distanceKm, false);

    private async Task<int> CreateClaimAsync(int employeeId, string title, CancellationToken cancellationToken, params LineRequest[] lines)
    {
        var claim = await claims.CreateAsync(new CreateClaimRequest(employeeId, title), cancellationToken);
        foreach (var line in lines)
        {
            await claims.AddLineAsync(claim.Id, line, cancellationToken);
        }

        return claim.Id;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sample data already present; seeding skipped")]
    private partial void LogSkipped();

    [LoggerMessage(Level = LogLevel.Information, Message = "Sample data seeded")]
    private partial void LogSeeded();
}
