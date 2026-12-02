using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Employees;

namespace ExpenseGuard.Application.Employees;

public sealed record EmployeeDto(int Id, string EmployeeNumber, string DisplayName, string Email, string Department, bool IsActive)
{
    public static EmployeeDto From(Employee employee) => new(
        employee.Id,
        employee.EmployeeNumber,
        employee.DisplayName,
        employee.Email,
        employee.Department,
        employee.IsActive);
}

public sealed record CreateEmployeeRequest(string? EmployeeNumber, string? DisplayName, string? Email, string? Department);

public sealed record UpdateEmployeeRequest(string? DisplayName, string? Email, string? Department);

public sealed record EmployeeQuery(
    string? Search = null,
    string? Department = null,
    bool? IsActive = null,
    int? Page = null,
    int? PageSize = null) : IPagedQuery;
