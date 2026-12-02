using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Domain.Employees;

public sealed class Employee : AggregateRoot
{
    public const int EmployeeNumberMaxLength = 20;
    public const int DisplayNameMaxLength = 100;
    public const int EmailMaxLength = 254;
    public const int DepartmentMaxLength = 100;

    private Employee()
    {
    }

    public Employee(string employeeNumber, string displayName, string email, string department)
    {
        EmployeeNumber = Guard.Text(employeeNumber, "Employee number", EmployeeNumberMaxLength).ToUpperInvariant();
        SetDetails(displayName, email, department);
        IsActive = true;
    }

    public string EmployeeNumber { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string Department { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public void UpdateDetails(string displayName, string email, string department) =>
        SetDetails(displayName, email, department);

    public void Deactivate()
    {
        if (!IsActive)
        {
            throw new BusinessRuleException("employee_already_inactive", $"Employee {EmployeeNumber} is already inactive.");
        }

        IsActive = false;
    }

    public void Activate()
    {
        if (IsActive)
        {
            throw new BusinessRuleException("employee_already_active", $"Employee {EmployeeNumber} is already active.");
        }

        IsActive = true;
    }

    private void SetDetails(string displayName, string email, string department)
    {
        DisplayName = Guard.Text(displayName, "Display name", DisplayNameMaxLength);
        Email = Guard.Text(email, "Email", EmailMaxLength).ToLowerInvariant();
        Department = Guard.Text(department, "Department", DepartmentMaxLength);
    }
}
