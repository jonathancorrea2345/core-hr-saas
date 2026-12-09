using CoreHr.Domain.Employees;

namespace CoreHr.Domain.Tests;

public class TerminationTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Leaving = Guid.NewGuid();
    private static readonly DateOnly Hired = new(2026, 3, 1);
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly EmploymentSituation Assistant = new(Guid.NewGuid(), "Assistant", Guid.NewGuid(), "Operations", null);

    private static EmploymentHistory History(params DateOnly[] changes)
    {
        var history = new EmploymentHistory([EmployeeAssignment.Initial(Tenant, Leaving, Hired, Assistant)]);
        foreach (var day in changes)
        {
            history.Record(Assistant with { PositionId = Guid.NewGuid(), PositionName = day.ToString("o") }, day, Today);
        }

        return history;
    }

    [Theory]
    [InlineData(2026, 12, 7)]
    [InlineData(2026, 6, 1)]
    [InlineData(2026, 3, 1)]
    public void A_date_between_the_last_change_and_today_is_accepted(int year, int month, int day)
    {
        Assert.True(Termination.AcceptsDate(new DateOnly(year, month, day), Today, Hired, History(), null));
    }

    [Fact]
    public void A_future_date_is_rejected()
    {
        Assert.False(Termination.AcceptsDate(Today.AddDays(1), Today, Hired, History(), null));
    }

    [Fact]
    public void A_date_before_the_hire_date_is_rejected()
    {
        Assert.False(Termination.AcceptsDate(Hired.AddDays(-1), Today, Hired, History(), null));
    }

    [Fact]
    public void A_date_before_the_last_history_entry_is_rejected()
    {
        var history = History(new DateOnly(2026, 6, 1));

        Assert.False(Termination.AcceptsDate(new DateOnly(2026, 5, 31), Today, Hired, history, null));
        Assert.True(Termination.AcceptsDate(new DateOnly(2026, 6, 1), Today, Hired, history, null));
    }

    [Fact]
    public void A_date_before_the_last_change_of_a_direct_report_is_rejected()
    {
        var reportChanged = new DateOnly(2026, 8, 15);

        Assert.False(Termination.AcceptsDate(reportChanged.AddDays(-1), Today, Hired, History(), reportChanged));
        Assert.True(Termination.AcceptsDate(reportChanged, Today, Hired, History(), reportChanged));
    }

    [Fact]
    public void Nobody_who_has_not_started_yet_can_be_terminated_on_any_date()
    {
        var hire = Today.AddDays(10);
        var notStarted = new EmploymentHistory([EmployeeAssignment.Initial(Tenant, Leaving, hire, Assistant)]);

        Assert.False(Termination.AcceptsDate(hire, Today, hire, notStarted, null));
        Assert.False(Termination.AcceptsDate(Today, Today, hire, notStarted, null));
    }

    [Theory]
    [InlineData("resignation", TerminationReason.Resignation)]
    [InlineData("dismissal", TerminationReason.Dismissal)]
    [InlineData("contract_end", TerminationReason.ContractEnd)]
    [InlineData("retirement", TerminationReason.Retirement)]
    [InlineData("death", TerminationReason.Death)]
    [InlineData("other", TerminationReason.Other)]
    public void A_reason_is_read_by_its_name(string typed, TerminationReason expected)
    {
        Assert.True(Termination.TryReadReason(typed, out var reason));
        Assert.Equal(expected, reason);
    }
    [Theory]
    [InlineData(TerminationReason.Resignation, "resignation")]
    [InlineData(TerminationReason.ContractEnd, "contract_end")]
    [InlineData(TerminationReason.Other, "other")]
    public void A_reason_is_named_as_the_API_names_it(TerminationReason reason, string expected)
    {
        Assert.Equal(expected, Termination.NameOf(reason));
        Assert.True(Termination.TryReadReason(Termination.NameOf(reason), out var back));
        Assert.Equal(reason, back);
    }


    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Resignation")]
    [InlineData("quit")]
    [InlineData("0")]
    public void Anything_else_is_not_a_reason(string? typed)
    {
        Assert.False(Termination.TryReadReason(typed, out _));
    }

    [Fact]
    public void Reassigning_a_manager_changes_it_and_bumps_the_version()
    {
        var employee = Hire();
        var version = employee.Version;
        var manager = Guid.NewGuid();

        employee.ReassignManager(manager);

        Assert.Equal((manager, version + 1), (employee.ManagerId, employee.Version));
    }

    [Fact]
    public void Someone_terminated_cannot_get_a_manager()
    {
        var employee = Hire();
        employee.Terminate(new DateOnly(2026, 12, 1));

        Assert.Throws<InvalidOperationException>(() => employee.ReassignManager(Guid.NewGuid()));
    }

    [Fact]
    public void The_known_reasons_are_the_six_of_the_spec()
    {
        Assert.Equal(
            ["Resignation", "Dismissal", "ContractEnd", "Retirement", "Death", "Other"],
            Enum.GetNames<TerminationReason>());
    }

    // Reporting lines used below: boss <- leaving <- (a, b); a <- deep; stranger is unrelated.
    private static readonly Guid Boss = Guid.NewGuid();
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid Deep = Guid.NewGuid();
    private static readonly Guid Stranger = Guid.NewGuid();

    private static Guid? ParentOf(Guid id) =>
        id == Leaving ? Boss : id == A || id == B ? Leaving : id == Deep ? A : null;

    [Fact]
    public void A_third_party_takes_every_report()
    {
        var plan = Termination.Reassign(Leaving, Boss, [A, B], Stranger, ParentOf);

        Assert.Equal(Stranger, plan[A]);
        Assert.Equal(Stranger, plan[B]);
        Assert.Equal(2, plan.Count);
    }

    [Fact]
    public void One_of_the_reports_inherits_the_manager_of_who_leaves_and_the_rest_report_to_them()
    {
        var plan = Termination.Reassign(Leaving, Boss, [A, B], A, ParentOf);

        Assert.Equal(Boss, plan[A]);
        Assert.Equal(A, plan[B]);
    }

    [Fact]
    public void One_of_the_reports_has_no_manager_when_who_leaves_had_none()
    {
        var plan = Termination.Reassign(Leaving, null, [A, B], B, ParentOf);

        Assert.Null(plan[B]);
        Assert.Equal(B, plan[A]);
    }

    [Fact]
    public void Who_leaves_cannot_be_the_new_manager()
    {
        Assert.False(Termination.CanReassignTo(Leaving, [A, B], Leaving, ParentOf));
    }

    [Fact]
    public void Someone_who_depends_on_a_report_cannot_be_the_new_manager()
    {
        Assert.False(Termination.CanReassignTo(Leaving, [A, B], Deep, ParentOf));
        Assert.Throws<InvalidOperationException>(() => Termination.Reassign(Leaving, Boss, [A, B], Deep, ParentOf));
    }

    [Theory]
    [MemberData(nameof(Admitted))]
    public void A_report_a_third_party_or_the_manager_above_can_be_the_new_manager(Guid newManager)
    {
        Assert.True(Termination.CanReassignTo(Leaving, [A, B], newManager, ParentOf));
    }

    public static TheoryData<Guid> Admitted => new() { A, B, Stranger, Boss };

    [Fact]
    public void A_loop_in_the_data_ends_the_check_and_admits_nobody_in_it()
    {
        static Guid? Loop(Guid id) => id == Stranger ? Deep : id == Deep ? Stranger : null;

        Assert.False(Termination.CanReassignTo(Leaving, [A, B], Stranger, Loop));
    }

    private static Employee Hire() =>
        Employee.Create(Tenant, new EmployeeDetails("Ana", "Perez", Guid.NewGuid(), "1", "ana@acme.test", Hired,
            Guid.NewGuid(), Guid.NewGuid(), null, null, null, Boss), DateTimeOffset.UtcNow);

    [Fact]
    public void Terminating_records_the_date_drops_the_manager_and_bumps_the_version()
    {
        var employee = Hire();
        var version = employee.Version;

        employee.Terminate(new DateOnly(2026, 12, 1));

        Assert.True(employee.IsTerminated);
        Assert.Equal(new DateOnly(2026, 12, 1), employee.TerminatedOn);
        Assert.Null(employee.ManagerId);
        Assert.Equal(version + 1, employee.Version);
    }

    [Fact]
    public void Terminating_someone_already_terminated_is_refused()
    {
        var employee = Hire();
        employee.Terminate(new DateOnly(2026, 12, 1));

        Assert.Throws<InvalidOperationException>(() => employee.Terminate(new DateOnly(2026, 12, 2)));
    }

    [Fact]
    public void Someone_terminated_cannot_be_edited()
    {
        var employee = Hire();
        employee.Terminate(new DateOnly(2026, 12, 1));

        Assert.Throws<InvalidOperationException>(() =>
            employee.Edit(new EmployeeDetails("Ana", "Perez", employee.DocumentTypeId, "1", "ana@acme.test", Hired,
                employee.PositionId!.Value, employee.DepartmentId!.Value, null, null, null, null)));
    }
}
