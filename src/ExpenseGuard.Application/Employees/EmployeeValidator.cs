using System.Text.RegularExpressions;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Employees;

namespace ExpenseGuard.Application.Employees;

public static partial class EmployeeValidator
{
    public const int SearchMaxLength = 100;

    public static ValidationResult Validate(CreateEmployeeRequest request) => new ValidationBuilder()
        .Required(request.EmployeeNumber, "employeeNumber", Employee.EmployeeNumberMaxLength)
        .Matches(request.EmployeeNumber, "employeeNumber", EmployeeNumberPattern(), "Can only contain letters, digits and dashes.")
        .Required(request.DisplayName, "displayName", Employee.DisplayNameMaxLength)
        .Email(request.Email, "email", Employee.EmailMaxLength)
        .Required(request.Department, "department", Employee.DepartmentMaxLength)
        .Build();

    public static ValidationResult Validate(UpdateEmployeeRequest request) => new ValidationBuilder()
        .Required(request.DisplayName, "displayName", Employee.DisplayNameMaxLength)
        .Email(request.Email, "email", Employee.EmailMaxLength)
        .Required(request.Department, "department", Employee.DepartmentMaxLength)
        .Build();

    public static ValidationResult Validate(EmployeeQuery query) => new ValidationBuilder()
        .Optional(query.Search, "search", SearchMaxLength)
        .Optional(query.Department, "department", Employee.DepartmentMaxLength)
        .Paging(query)
        .Build();

    [GeneratedRegex("^[A-Za-z0-9-]+$")]
    private static partial Regex EmployeeNumberPattern();
}
