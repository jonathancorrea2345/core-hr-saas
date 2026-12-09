using CoreHr.Domain.Employees;

namespace CoreHr.Domain.Tests;

public class EmployeeContactTests
{
    private static Employee Ana() => Employee.Create(
        Guid.NewGuid(),
        new EmployeeDetails("Ana", "Perez", Guid.NewGuid(), "1", "ana@acme.test", new DateOnly(2026, 3, 1), Guid.NewGuid(), Guid.NewGuid(),
            "300 111 2222", "ana.home@example.com", "Calle 1"),
        DateTimeOffset.UtcNow);

    [Fact]
    public void Changing_the_contact_names_the_fields_without_their_values_and_raises_the_version()
    {
        var employee = Ana();

        var changes = employee.EditContact("300 999 0000", "ana.home@example.com", "Calle 2");

        Assert.Equal([new EmployeeChange(EmployeeFields.Phone), new EmployeeChange(EmployeeFields.Address)], changes);
        Assert.Equal(("300 999 0000", "ana.home@example.com", "Calle 2", 2), (employee.Phone, employee.PersonalEmail, employee.Address, employee.Version));
    }

    [Fact]
    public void The_same_contact_changes_nothing_and_keeps_the_version()
    {
        var employee = Ana();

        var changes = employee.EditContact("300 111 2222", "ana.home@example.com", "Calle 1");

        Assert.Empty(changes);
        Assert.Equal(1, employee.Version);
    }

    [Fact]
    public void A_blank_contact_is_removed_and_the_text_is_trimmed()
    {
        var employee = Ana();

        var changes = employee.EditContact("  ", "  ANA.new@Example.com ", "  Calle   3  ");

        Assert.Equal(3, changes.Count);
        Assert.Equal((null, "ANA.new@Example.com", "Calle   3"), (employee.Phone, employee.PersonalEmail, employee.Address));
    }

    [Theory]
    [InlineData("not-an-email", null, EmployeeFields.PersonalEmail)]
    [InlineData("ana@example.com", "", null)]
    public void An_invalid_contact_is_named(string personalEmail, string? ignored, string? invalid)
    {
        var fields = Employee.InvalidContactFields("300", personalEmail, ignored);

        Assert.Equal(invalid is null ? [] : [invalid], fields);
    }

    [Fact]
    public void Too_long_a_phone_or_address_is_named()
    {
        var fields = Employee.InvalidContactFields(new string('1', 500), null, new string('a', 2000));

        Assert.Equal([EmployeeFields.Phone, EmployeeFields.Address], fields);
    }

    [Fact]
    public void An_invalid_contact_changes_nothing()
    {
        var employee = Ana();

        Assert.Throws<ArgumentException>(() => employee.EditContact("300", "not-an-email", "Calle 9"));

        Assert.Equal(("300 111 2222", "ana.home@example.com", "Calle 1", 1), (employee.Phone, employee.PersonalEmail, employee.Address, employee.Version));
    }

    [Fact]
    public void Someone_who_left_cannot_change_their_contact()
    {
        var employee = Ana();
        employee.Terminate(new DateOnly(2026, 6, 1));

        Assert.Throws<InvalidOperationException>(() => employee.EditContact("300", null, null));
    }
}
