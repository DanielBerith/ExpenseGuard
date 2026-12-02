using ExpenseGuard.Application.Audit;
using ExpenseGuard.Application.Categories;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Application.Employees;
using ExpenseGuard.Application.Reports;
using ExpenseGuard.Domain.Policies;
using ExpenseGuard.Domain.Reporting;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseGuard.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<ExpensePolicyEvaluator>();
        services.AddSingleton<MonthlyTotalsCalculator>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<PolicyCheckService>();
        services.AddScoped<ClaimService>();
        services.AddScoped<ReportService>();
        services.AddScoped<AuditService>();
        return services;
    }
}
