using CoreHr.Domain.Employees;

namespace CoreHr.Domain.Tests;

public class EmployeeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    private static readonly EmployeeDetails Valid = new(
        FirstName: "Ana",
        LastName: "Restrepo",
        DocumentTypeId: Guid.NewGuid(),
        DocumentNumber: "AB-123",
        WorkEmail: "ana@andina.example",
        HireDate: new DateOnly(2026, 3, 1),
        PositionId: Guid.NewGuid(),
        DepartmentId: Guid.NewGuid());

    [Fact]
    public void An_employee_keeps_its_data_trimmed_and_blank_optional_data_as_absent()
    {
        var tenant = Guid.NewGuid();
        var details = Valid with
        {
            FirstName = "  Ana ",
            DocumentNumber = " AB-123 ",
            WorkEmail = " ana@andina.example ",
            Phone = "   ",
            PersonalEmail = "",
            Address = " Calle 1 # 2-3 ",
        };

        var employee = Employee.Create(tenant, details, Now);

        Assert.Equal(tenant, employee.TenantId);
        Assert.NotEqual(Guid.Empty, employee.Id);
        Assert.Equal(
            ("Ana", "Restrepo", "AB-123", "ana@andina.example"),
            (employee.FirstName, employee.LastName, employee.DocumentNumber, employee.WorkEmail));
        Assert.Equal((null, null, "Calle 1 # 2-3"), (employee.Phone, employee.PersonalEmail, employee.Address));
        Assert.Equal(new DateOnly(2026, 3, 1), employee.HireDate);
        Assert.Equal(
            (Valid.DocumentTypeId, Valid.PositionId, Valid.DepartmentId),
            (employee.DocumentTypeId, employee.PositionId, employee.DepartmentId));
    }

    [Fact]
    public void The_hire_date_may_be_in_the_future() =>
        Assert.Empty(Employee.InvalidFields(Valid with { HireDate = new DateOnly(2030, 1, 1) }));

    public static TheoryData<EmployeeDetails, string> Rejected => new()
    {
        { Valid with { FirstName = " " }, EmployeeFields.FirstName },
        { Valid with { LastName = null }, EmployeeFields.LastName },
        { Valid with { FirstName = new string('a', 101) }, EmployeeFields.FirstName },
        { Valid with { LastName = "Res\ttrepo" }, EmployeeFields.LastName },
        { Valid with { DocumentTypeId = Guid.Empty }, EmployeeFields.DocumentType },
        { Valid with { DocumentNumber = "" }, EmployeeFields.DocumentNumber },
        { Valid with { DocumentNumber = new string('1', 51) }, EmployeeFields.DocumentNumber },
        { Valid with { WorkEmail = null }, EmployeeFields.WorkEmail },
        { Valid with { WorkEmail = "ana" }, EmployeeFields.WorkEmail },
        { Valid with { WorkEmail = "Ana <ana@andina.example>" }, EmployeeFields.WorkEmail },
        { Valid with { WorkEmail = new string('a', 250) + "@x.example" }, EmployeeFields.WorkEmail },
        { Valid with { HireDate = null }, EmployeeFields.HireDate },
        { Valid with { PositionId = Guid.Empty }, EmployeeFields.Position },
        { Valid with { DepartmentId = Guid.Empty }, EmployeeFields.Department },
        { Valid with { Phone = new string('1', 31) }, EmployeeFields.Phone },
        { Valid with { PersonalEmail = "ana@" }, EmployeeFields.PersonalEmail },
        { Valid with { Address = new string('a', 301) }, EmployeeFields.Address },
    };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void An_invalid_field_is_named_and_no_employee_is_created(EmployeeDetails details, string field)
    {
        Assert.Equal([field], Employee.InvalidFields(details));
        Assert.Throws<ArgumentException>(() => Employee.Create(Guid.NewGuid(), details, Now));
    }

    [Fact]
    public void A_tenant_is_required() =>
        Assert.Throws<ArgumentException>(() => Employee.Create(Guid.Empty, Valid, Now));

    [Fact]
    public void Creating_reports_each_field_given_and_values_only_for_position_department_and_hire_date()
    {
        var employee = Employee.Create(Guid.NewGuid(), Valid with { Phone = "300" }, Now);

        Assert.Equal(
            [
                new EmployeeChange(EmployeeFields.FirstName),
                new EmployeeChange(EmployeeFields.LastName),
                new EmployeeChange(EmployeeFields.DocumentType),
                new EmployeeChange(EmployeeFields.DocumentNumber),
                new EmployeeChange(EmployeeFields.WorkEmail),
                new EmployeeChange(EmployeeFields.HireDate, NewValue: "2026-03-01"),
                new EmployeeChange(EmployeeFields.Position, NewValue: Valid.PositionId.ToString()),
                new EmployeeChange(EmployeeFields.Department, NewValue: Valid.DepartmentId.ToString()),
                new EmployeeChange(EmployeeFields.Phone),
            ],
            employee.CreationChanges());
    }

    [Fact]
    public void The_searchable_name_ignores_accents_and_letter_case_and_follows_the_name()
    {
        var employee = Employee.Create(Guid.NewGuid(), Valid with { FirstName = "María", LastName = "Muñoz Güell" }, Now);

        Assert.Equal("maria munoz guell", employee.SearchName);

        employee.Edit(Valid with { FirstName = "Zoë" });

        Assert.Equal("zoe restrepo", employee.SearchName);
    }

    [Fact]
    public void Invisible_characters_are_dropped_from_the_document_number_and_the_emails()
    {
        var employee = Employee.Create(
            Guid.NewGuid(),
            Valid with
            {
                DocumentNumber = "\uFEFFAB\u200B-123",
                WorkEmail = "ana\u200B@andina.example",
                PersonalEmail = "ana\u2060@home.example",
            },
            Now);

        Assert.Equal(
            ("AB-123", "ana@andina.example", "ana@home.example"),
            (employee.DocumentNumber, employee.WorkEmail, employee.PersonalEmail));
        Assert.Equal(
            [EmployeeFields.DocumentNumber],
            Employee.InvalidFields(Valid with { DocumentNumber = "\u200B \u200B" }));
    }

    [Fact]
    public void A_typed_search_is_read_like_a_name_is_kept()
    {
        Assert.True(Employee.TryReadNameSearch("  MUÑOZ ", out var term));
        Assert.Equal("munoz", term);
        Assert.False(Employee.TryReadNameSearch("\u0301", out _));
    }

    [Fact]
    public void Editing_without_changes_reports_none()
    {
        var employee = Employee.Create(Guid.NewGuid(), Valid, Now);

        Assert.Empty(employee.Edit(Valid with { FirstName = " Ana " }));
    }

    [Fact]
    public void The_version_grows_only_when_something_changes()
    {
        var employee = Employee.Create(Guid.NewGuid(), Valid, Now);
        var registered = employee.Version;

        employee.Edit(Valid);
        var unchanged = employee.Version;
        employee.Edit(Valid with { Phone = "300 999" });

        Assert.Equal((1, 1, 2), (registered, unchanged, employee.Version));
    }

    [Fact]
    public void A_manager_is_recorded_by_id_when_given_changed_or_removed()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var employee = Employee.Create(Guid.NewGuid(), Valid with { ManagerId = first }, Now);
        var registered = employee.CreationChanges().Single(change => change.Field == EmployeeFields.Manager);

        var changed = employee.Edit(Valid with { ManagerId = second });
        var removed = employee.Edit(Valid);

        Assert.Equal(new EmployeeChange(EmployeeFields.Manager, NewValue: first.ToString()), registered);
        Assert.Equal([new EmployeeChange(EmployeeFields.Manager, first.ToString(), second.ToString())], changed);
        Assert.Equal([new EmployeeChange(EmployeeFields.Manager, second.ToString())], removed);
        Assert.Equal((null, 3), (employee.ManagerId, employee.Version));
    }

    [Fact]
    public void Nobody_is_their_own_manager()
    {
        var employee = Employee.Create(Guid.NewGuid(), Valid, Now);

        Assert.Throws<InvalidOperationException>(() => employee.Edit(Valid with { ManagerId = employee.Id, LastName = "Gil" }));
        Assert.Equal((null, Valid.LastName, 1), (employee.ManagerId, employee.LastName, employee.Version));
    }

    [Theory]
    [InlineData(null, true, null)]
    [InlineData("   ", true, null)]
    [InlineData(" Boss@Andina.example ", true, "Boss@Andina.example")]
    [InlineData("not an email", false, null)]
    public void The_email_of_a_manager_is_read_as_work_emails_are_kept(string? typed, bool readable, string? expected)
    {
        var read = Employee.TryReadManagerEmail(typed, out var email);

        Assert.Equal((readable, expected), (read, email));
    }

    [Fact]
    public void A_change_of_personal_data_names_the_field_without_any_value()
    {
        var employee = Employee.Create(Guid.NewGuid(), Valid, Now);

        var changes = employee.Edit(Valid with
        {
            FirstName = "Ana María",
            LastName = "Gil",
            DocumentTypeId = Guid.NewGuid(),
            DocumentNumber = "CD-9",
            WorkEmail = "gil@andina.example",
            Phone = "+57 300 000 0000",
            PersonalEmail = "ana@home.example",
            Address = "Calle 9",
        });

        Assert.Equal(
            [
                EmployeeFields.FirstName, EmployeeFields.LastName, EmployeeFields.DocumentType,
                EmployeeFields.DocumentNumber, EmployeeFields.WorkEmail, EmployeeFields.Phone,
                EmployeeFields.PersonalEmail, EmployeeFields.Address,
            ],
            changes.Select(change => change.Field));
        Assert.All(changes, change => Assert.Equal((null, null), (change.OldValue, change.NewValue)));
        Assert.Equal("Gil", employee.LastName);
    }

    [Fact]
    public void A_change_of_position_department_or_hire_date_keeps_both_values()
    {
        var employee = Employee.Create(Guid.NewGuid(), Valid, Now);
        var position = Guid.NewGuid();
        var department = Guid.NewGuid();

        var changes = employee.Edit(Valid with
        {
            HireDate = new DateOnly(2026, 4, 15),
            PositionId = position,
            DepartmentId = department,
        });

        Assert.Equal(
            [
                new EmployeeChange(EmployeeFields.HireDate, "2026-03-01", "2026-04-15"),
                new EmployeeChange(EmployeeFields.Position, Valid.PositionId.ToString(), position.ToString()),
                new EmployeeChange(EmployeeFields.Department, Valid.DepartmentId.ToString(), department.ToString()),
            ],
            changes);
    }

    [Fact]
    public void A_rejected_edit_changes_nothing()
    {
        var employee = Employee.Create(Guid.NewGuid(), Valid, Now);

        Assert.Throws<ArgumentException>(() => employee.Edit(Valid with { LastName = "Gil", WorkEmail = "nope" }));
        Assert.Equal(("Restrepo", "ana@andina.example"), (employee.LastName, employee.WorkEmail));
    }
}
