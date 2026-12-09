using CoreHr.Domain.Employees;

namespace CoreHr.Domain.Tests;

public class RehireTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Person = Guid.NewGuid();
    private static readonly DateOnly Hired = new(2026, 3, 1);
    private static readonly DateOnly Left = new(2026, 6, 1);
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly EmploymentSituation Before = new(Guid.NewGuid(), "Analyst", Guid.NewGuid(), "Sales", null);

    private static EmploymentHistory History(DateOnly? periodStart = null, DateOnly? firstTerminatedOn = null, params EmployeeAssignment[] more) =>
        new([EmployeeAssignment.Initial(Tenant, Person, Hired, Before), .. more], periodStart, firstTerminatedOn);

    private static Employee LeftEmployee()
    {
        var employee = Employee.Create(Tenant, new EmployeeDetails("Ana", "Perez", Guid.NewGuid(), "1", "ana@acme.test", Hired,
            Before.PositionId, Before.DepartmentId, null, null, null, null), DateTimeOffset.UtcNow);
        employee.Terminate(Left);

        return employee;
    }

    [Theory]
    [InlineData(2026, 6, 1)]
    [InlineData(2026, 9, 15)]
    [InlineData(2026, 12, 7)]
    public void A_date_from_the_termination_to_today_is_accepted(int year, int month, int day)
    {
        Assert.True(Termination.AcceptsRehireDate(new DateOnly(year, month, day), Today, Left));
    }

    [Fact]
    public void A_date_before_the_termination_is_rejected()
    {
        Assert.False(Termination.AcceptsRehireDate(Left.AddDays(-1), Today, Left));
    }

    [Fact]
    public void A_future_date_is_rejected()
    {
        Assert.False(Termination.AcceptsRehireDate(Today.AddDays(1), Today, Left));
    }

    [Fact]
    public void Only_the_date_of_the_termination_annuls_it()
    {
        Assert.True(Termination.Annuls(Left, Left));
        Assert.False(Termination.Annuls(Left.AddDays(1), Left));
    }

    [Fact]
    public void Rehiring_makes_the_employee_active_again_with_the_new_situation_and_keeps_the_hire_date()
    {
        var employee = LeftEmployee();
        var version = employee.Version;
        var position = Guid.NewGuid();
        var department = Guid.NewGuid();
        var manager = Guid.NewGuid();

        employee.Rehire(position, department, manager);

        Assert.False(employee.IsTerminated);
        Assert.Null(employee.TerminatedOn);
        Assert.Equal((position, department, manager, Hired, version + 1),
            (employee.PositionId, employee.DepartmentId, employee.ManagerId, employee.HireDate, employee.Version));
    }

    [Fact]
    public void Only_someone_who_left_can_be_rehired()
    {
        var employee = Employee.Create(Tenant, new EmployeeDetails("Ana", "Perez", Guid.NewGuid(), "1", "ana@acme.test", Hired,
            Before.PositionId, Before.DepartmentId, null, null, null, null), DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => employee.Rehire(Guid.NewGuid(), Guid.NewGuid(), null));
    }

    [Fact]
    public void Nobody_is_rehired_under_themselves()
    {
        var employee = LeftEmployee();

        Assert.Throws<InvalidOperationException>(() => employee.Rehire(Guid.NewGuid(), Guid.NewGuid(), employee.Id));
        Assert.True(employee.IsTerminated);
    }

    [Fact]
    public void A_rehire_adds_an_entry_even_with_the_situation_they_had_before()
    {
        var history = History();

        var change = history.Rehire(Before, new DateOnly(2026, 9, 1), Left, Today);

        Assert.NotNull(change.Added);
        Assert.Equal(new DateOnly(2026, 9, 1), change.Added.EffectiveFrom);
        Assert.Equal(2, history.Entries.Count);
    }

    [Fact]
    public void A_rehire_on_the_day_of_the_termination_with_the_same_situation_changes_nothing()
    {
        var history = History();

        var change = history.Rehire(Before, Left, Left, Today);

        Assert.Equal(new HistoryChange(), change);
        Assert.Single(history.Entries);
    }

    [Fact]
    public void A_rehire_on_the_day_of_the_termination_with_another_position_is_a_change_of_that_day()
    {
        var history = History();
        var other = Before with { PositionId = Guid.NewGuid(), PositionName = "Seller" };

        history.Rehire(other, Left, Left, Today);

        Assert.Equal([Before.PositionId, other.PositionId], history.Entries.Select(entry => entry.PositionId));
        Assert.Equal(Left, history.Entries[^1].EffectiveFrom);
    }

    [Fact]
    public void Correcting_the_rehire_back_to_the_situation_before_the_termination_keeps_its_entry()
    {
        var seller = Before with { PositionId = Guid.NewGuid(), PositionName = "Seller" };
        var history = History();
        var rehired = new DateOnly(2026, 9, 1);
        history.Rehire(seller, rehired, Left, Today);
        var period = new EmploymentHistory(history.Entries, periodStart: rehired, firstTerminatedOn: Left);

        var change = period.Record(Before, rehired, Today);

        Assert.Equal(new HistoryChange(), change);
        Assert.Equal(2, period.Entries.Count);
        Assert.Equal(Before.PositionId, period.Entries[1].PositionId);
    }

    [Fact]
    public void Corrections_after_the_rehire_still_vanish_when_they_return_to_what_it_was()
    {
        var seller = Before with { PositionId = Guid.NewGuid(), PositionName = "Seller" };
        var history = History();
        var rehired = new DateOnly(2026, 9, 1);
        history.Rehire(Before, rehired, Left, Today);
        var period = new EmploymentHistory(history.Entries, periodStart: rehired, firstTerminatedOn: Left);
        var later = new DateOnly(2026, 11, 1);
        period.Record(seller, later, Today);

        var change = period.Record(Before, later, Today);

        Assert.NotNull(change.Removed);
        Assert.Equal(2, period.Entries.Count);
    }

    [Fact]
    public void Without_a_rehire_a_correction_back_to_the_previous_situation_still_removes_the_entry()
    {
        var history = History();
        var seller = Before with { PositionId = Guid.NewGuid(), PositionName = "Seller" };
        var day = new DateOnly(2026, 5, 1);
        history.Record(seller, day, Today);

        var change = history.Record(Before, day, Today);

        Assert.NotNull(change.Removed);
        Assert.Single(history.Entries);
    }

    [Fact]
    public void A_rehire_closes_the_termination_with_its_date()
    {
        var termination = EmployeeTermination.Open(Tenant, Person, Left, TerminationReason.Resignation);

        termination.Close(new DateOnly(2026, 9, 1));

        Assert.Equal(new DateOnly(2026, 9, 1), termination.RehiredOn);
    }

    [Fact]
    public void A_termination_closes_once_and_not_before_it_began()
    {
        var termination = EmployeeTermination.Open(Tenant, Person, Left, TerminationReason.Resignation);

        Assert.Throws<ArgumentOutOfRangeException>(() => termination.Close(Left.AddDays(-1)));
        termination.Close(Left);
        Assert.Throws<InvalidOperationException>(() => termination.Close(Left.AddDays(1)));
        Assert.Equal(Left, termination.RehiredOn);
    }

    [Fact]
    public void The_hire_date_cannot_move_past_the_first_termination()
    {
        var history = History(firstTerminatedOn: Left);

        Assert.False(history.CanStartOn(Left.AddDays(1)));
        Assert.True(history.CanStartOn(Left));
        Assert.Throws<InvalidOperationException>(() => history.StartOn(Left.AddDays(1)));
    }
}
