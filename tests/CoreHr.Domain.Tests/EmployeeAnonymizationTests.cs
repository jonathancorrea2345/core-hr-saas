using CoreHr.Domain.Employees;

namespace CoreHr.Domain.Tests;

public class EmployeeAnonymizationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 15, 0, 0, TimeSpan.Zero);

    private static Employee Ana() => Employee.Create(
        Guid.NewGuid(),
        new EmployeeDetails("Ana", "Perez", Guid.NewGuid(), "52123456", "ana@acme.test", new DateOnly(2026, 3, 1), Guid.NewGuid(), Guid.NewGuid(),
            "300 111 2222", "ana.home@example.com", "Calle 1"),
        Now);

    private static Employee AnaWhoLeft()
    {
        var employee = Ana();
        employee.Terminate(new DateOnly(2026, 6, 1));

        return employee;
    }

    [Theory]
    [InlineData("es", "Empleado", "anonimizado", "empleado anonimizado")]
    [InlineData("en", "Anonymized", "employee", "anonymized employee")]
    public void Whatever_identifies_the_person_is_replaced_or_erased(string language, string first, string last, string search)
    {
        var employee = AnaWhoLeft();

        employee.Anonymize(language, Now);

        Assert.Equal((first, last, search), (employee.FirstName, employee.LastName, employee.SearchName));
        Assert.Equal($"anon-{employee.Id:N}", employee.DocumentNumber);
        Assert.Equal($"anon-{employee.Id:N}@anonymized.invalid", employee.WorkEmail);
        Assert.Equal((null, null, null), (employee.Phone, employee.PersonalEmail, employee.Address));
        Assert.Equal((Now, true), (employee.AnonymizedAt, employee.IsAnonymized));
    }

    [Fact]
    public void The_dates_are_kept_and_open_edits_become_stale()
    {
        var employee = AnaWhoLeft();
        var version = employee.Version;

        employee.Anonymize("es", Now);

        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 6, 1), version + 1), (employee.HireDate, employee.TerminatedOn!.Value, employee.Version));
    }

    [Fact]
    public void Someone_active_cannot_be_anonymized()
    {
        var employee = Ana();

        Assert.Throws<InvalidOperationException>(() => employee.Anonymize("es", Now));
        Assert.Equal(("Ana", false), (employee.FirstName, employee.IsAnonymized));
    }

    [Fact]
    public void Nobody_is_anonymized_twice()
    {
        var employee = AnaWhoLeft();
        employee.Anonymize("es", Now);

        Assert.Throws<InvalidOperationException>(() => employee.Anonymize("es", Now));
    }

    [Fact]
    public void Who_was_anonymized_cannot_come_back()
    {
        var employee = AnaWhoLeft();
        employee.Anonymize("es", Now);

        Assert.Throws<InvalidOperationException>(() => employee.Rehire(Guid.NewGuid(), Guid.NewGuid(), null));
        Assert.True(employee.IsTerminated);
    }
}
