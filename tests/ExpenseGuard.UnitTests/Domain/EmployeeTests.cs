using ExpenseGuard.Domain.Common;
using ExpenseGuard.Domain.Employees;

namespace ExpenseGuard.UnitTests.Domain;

public class EmployeeTests
{
    [Fact]
    public void New_employee_is_active_with_normalised_values()
    {
        var employee = new Employee(" e001 ", " Employee 001 ", " User1@Example.com ", " Department A ");

        Assert.Equal("E001", employee.EmployeeNumber);
        Assert.Equal("Employee 001", employee.DisplayName);
        Assert.Equal("user1@example.com", employee.Email);
        Assert.Equal("Department A", employee.Department);
        Assert.True(employee.IsActive);
    }

    [Theory]
    [InlineData("", "Employee 001", "user1@example.com", "Department A")]
    [InlineData("E001", "", "user1@example.com", "Department A")]
    [InlineData("E001", "Employee 001", "", "Department A")]
    [InlineData("E001", "Employee 001", "user1@example.com", " ")]
    public void New_employee_needs_every_field(string number, string name, string email, string department)
    {
        var exception = Assert.Throws<BusinessRuleException>(() => new Employee(number, name, email, department));

        Assert.Equal("required", exception.Code);
    }

    [Fact]
    public void Employee_number_longer_than_the_maximum_is_rejected()
    {
        var number = new string('1', Employee.EmployeeNumberMaxLength + 1);

        Assert.Throws<BusinessRuleException>(() => new Employee(number, "Employee 001", "user1@example.com", "Department A"));
    }

    [Fact]
    public void Update_details_replaces_name_email_and_department()
    {
        var employee = TestData.Employee();

        employee.UpdateDetails("Employee 001 Renamed", "USER9@example.com", "Department B");

        Assert.Equal("Employee 001 Renamed", employee.DisplayName);
        Assert.Equal("user9@example.com", employee.Email);
        Assert.Equal("Department B", employee.Department);
        Assert.Equal("E001", employee.EmployeeNumber);
    }

    [Fact]
    public void Update_details_checks_the_values()
    {
        var employee = TestData.Employee();

        Assert.Throws<BusinessRuleException>(() => employee.UpdateDetails("", "user1@example.com", "Department A"));
    }

    [Fact]
    public void Deactivate_then_activate_round_trips()
    {
        var employee = TestData.Employee();

        employee.Deactivate();
        Assert.False(employee.IsActive);

        employee.Activate();
        Assert.True(employee.IsActive);
    }

    [Fact]
    public void Deactivating_twice_is_rejected()
    {
        var employee = TestData.Employee(active: false);

        var exception = Assert.Throws<BusinessRuleException>(employee.Deactivate);

        Assert.Equal("employee_already_inactive", exception.Code);
    }

    [Fact]
    public void Activating_an_active_employee_is_rejected()
    {
        var exception = Assert.Throws<BusinessRuleException>(TestData.Employee().Activate);

        Assert.Equal("employee_already_active", exception.Code);
    }
}
