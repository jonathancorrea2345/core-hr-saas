using System.Globalization;

namespace CoreHr.Domain.Employees;

/// <summary>A person who works in a company. It may exist without a user account.</summary>
public sealed class Employee
{
    public const int MaxNameLength = 100;
    public const int MaxDocumentNumberLength = 50;
    public const int MaxEmailLength = 254;
    public const int MaxPhoneLength = 30;
    public const int MaxAddressLength = 300;

    // For EF Core.
    private Employee()
    {
        FirstName = LastName = SearchName = DocumentNumber = WorkEmail = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string FirstName { get; private set; }

    public string LastName { get; private set; }

    /// <summary>The full name as it is searched: lower case and without accents. It always follows the name.</summary>
    public string SearchName { get; private set; }

    public Guid DocumentTypeId { get; private set; }

    public string DocumentNumber { get; private set; }

    public string WorkEmail { get; private set; }

    /// <summary>A calendar date: it means the same day in every time zone.</summary>
    public DateOnly HireDate { get; private set; }

    /// <summary>Null once the employee left: the position they held stays in the history.</summary>
    public Guid? PositionId { get; private set; }

    /// <summary>Null once the employee left: the department they held stays in the history.</summary>
    public Guid? DepartmentId { get; private set; }

    public string? Phone { get; private set; }

    public string? PersonalEmail { get; private set; }

    public string? Address { get; private set; }

    public Guid? ManagerId { get; private set; }

    /// <summary>The day the employee left, or null while they are active.</summary>
    public DateOnly? TerminatedOn { get; private set; }

    public bool IsTerminated => TerminatedOn is not null;

    /// <summary>When what identifies the person was removed for good, or null while it is kept.</summary>
    public DateTimeOffset? AnonymizedAt { get; private set; }

    public bool IsAnonymized => AnonymizedAt is not null;

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Grows with every change, so an edit made over older data can be told apart.</summary>
    public int Version { get; private set; }

    public static Employee Create(Guid tenantId, EmployeeDetails details, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant is required.", nameof(tenantId));
        }

        var employee = new Employee
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            CreatedAt = now.ToUniversalTime(),
            Version = 1,
        };
        employee.Apply(Accepted(details));

        return employee;
    }

    /// <summary>The fields that are missing or not acceptable, named as in <see cref="EmployeeFields"/>.</summary>
    public static IReadOnlyList<string> InvalidFields(EmployeeDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        var invalid = new List<string>();
        Check(TextInput.Clean(details.FirstName, MaxNameLength) is not null, EmployeeFields.FirstName);
        Check(TextInput.Clean(details.LastName, MaxNameLength) is not null, EmployeeFields.LastName);
        Check(details.DocumentTypeId != Guid.Empty, EmployeeFields.DocumentType);
        Check(TextInput.CleanIdentifier(details.DocumentNumber, MaxDocumentNumberLength) is not null, EmployeeFields.DocumentNumber);
        Check(IsEmail(details.WorkEmail), EmployeeFields.WorkEmail);
        Check(details.HireDate is not null, EmployeeFields.HireDate);
        Check(details.PositionId != Guid.Empty, EmployeeFields.Position);
        Check(details.DepartmentId != Guid.Empty, EmployeeFields.Department);
        invalid.AddRange(InvalidContactFields(details.Phone, details.PersonalEmail, details.Address));

        return invalid;

        void Check(bool valid, string field)
        {
            if (!valid)
            {
                invalid.Add(field);
            }
        }
    }

    /// <summary>The contact fields that are not acceptable, named as in <see cref="EmployeeFields"/>. Each one is optional.</summary>
    public static IReadOnlyList<string> InvalidContactFields(string? phone, string? personalEmail, string? address)
    {
        var invalid = new List<string>();
        if (!IsAbsentOr(phone, value => TextInput.Clean(value, MaxPhoneLength) is not null))
        {
            invalid.Add(EmployeeFields.Phone);
        }

        if (!IsAbsentOr(personalEmail, IsEmail))
        {
            invalid.Add(EmployeeFields.PersonalEmail);
        }

        if (!IsAbsentOr(address, value => TextInput.Clean(value, MaxAddressLength) is not null))
        {
            invalid.Add(EmployeeFields.Address);
        }

        return invalid;
    }

    /// <summary>
    /// Replaces the contact data, which is all that the employee may change of their own record, and says which fields
    /// changed. Nothing changes when any field is invalid.
    /// </summary>
    public IReadOnlyList<EmployeeChange> EditContact(string? phone, string? personalEmail, string? address)
    {
        if (IsTerminated)
        {
            throw new InvalidOperationException("Someone who left cannot be edited.");
        }

        var invalid = InvalidContactFields(phone, personalEmail, address);
        if (invalid.Count > 0)
        {
            // Only field names: the message may be logged, and the values are personal data.
            throw new ArgumentException($"Invalid fields: {string.Join(", ", invalid)}.", nameof(phone));
        }

        var nextPhone = TextInput.Clean(phone, MaxPhoneLength);
        var nextEmail = TextInput.CleanIdentifier(personalEmail, MaxEmailLength);
        var nextAddress = TextInput.Clean(address, MaxAddressLength);

        var changes = new List<EmployeeChange>();
        if (Phone != nextPhone)
        {
            changes.Add(new EmployeeChange(EmployeeFields.Phone));
        }

        if (PersonalEmail != nextEmail)
        {
            changes.Add(new EmployeeChange(EmployeeFields.PersonalEmail));
        }

        if (Address != nextAddress)
        {
            changes.Add(new EmployeeChange(EmployeeFields.Address));
        }

        if (changes.Count > 0)
        {
            Phone = nextPhone;
            PersonalEmail = nextEmail;
            Address = nextAddress;
            Version++;
        }

        return changes;
    }

    /// <summary>
    /// Reads what was typed to search by name. A blank text gives no term, so it filters nothing; a text that no name
    /// can hold returns false.
    /// </summary>
    public static bool TryReadNameSearch(string? typed, out string? term)
    {
        term = null;
        if (string.IsNullOrWhiteSpace(typed))
        {
            return true;
        }

        // The longest full name: first name, a space and last name. Read as names are kept, so accents do not matter.
        term = TextInput.Clean(typed, (MaxNameLength * 2) + 1) is { } cleaned ? TextInput.Searchable(cleaned) : null;

        // A lone accent leaves nothing to look for, which must not mean everyone.
        return !string.IsNullOrEmpty(term);
    }

    /// <summary>
    /// Reads the work email typed to name a manager. A blank text means no manager; a text that no work email can be
    /// returns false.
    /// </summary>
    public static bool TryReadManagerEmail(string? typed, out string? email)
    {
        email = null;
        if (string.IsNullOrWhiteSpace(typed))
        {
            return true;
        }

        if (!IsEmail(typed))
        {
            return false;
        }

        email = TextInput.CleanIdentifier(typed, MaxEmailLength);

        return true;
    }

    /// <summary>The document number as it would be kept, or null when it is not acceptable.</summary>
    public static string? CleanDocumentNumber(string? typed) => TextInput.CleanIdentifier(typed, MaxDocumentNumberLength);

    /// <summary>The fields given when the employee was registered, with values only where an edit would keep them.</summary>
    public IReadOnlyList<EmployeeChange> CreationChanges()
    {
        List<EmployeeChange> changes =
        [
            new(EmployeeFields.FirstName),
            new(EmployeeFields.LastName),
            new(EmployeeFields.DocumentType),
            new(EmployeeFields.DocumentNumber),
            new(EmployeeFields.WorkEmail),
            new(EmployeeFields.HireDate, NewValue: Day(HireDate)),
            new(EmployeeFields.Position, NewValue: PositionId.ToString()),
            new(EmployeeFields.Department, NewValue: DepartmentId.ToString()),
        ];

        if (ManagerId is not null)
        {
            changes.Add(new(EmployeeFields.Manager, NewValue: ManagerId.ToString()));
        }

        if (Phone is not null)
        {
            changes.Add(new(EmployeeFields.Phone));
        }

        if (PersonalEmail is not null)
        {
            changes.Add(new(EmployeeFields.PersonalEmail));
        }

        if (Address is not null)
        {
            changes.Add(new(EmployeeFields.Address));
        }

        return changes;
    }

    /// <summary>
    /// Makes edits already open stale without changing any data, as when the work email that names this employee's
    /// manager stops being theirs: saving it again could fail or name someone else.
    /// </summary>
    public void OutdateOpenEdits() => Version++;

    /// <summary>
    /// Records that the employee left on that day and drops their manager. The date is checked with
    /// <see cref="Termination.AcceptsDate"/>, which needs the history and the reports.
    /// </summary>
    public void Terminate(DateOnly on)
    {
        if (IsTerminated)
        {
            throw new InvalidOperationException("The employee already left.");
        }

        TerminatedOn = on;
        PositionId = null;
        DepartmentId = null;
        ManagerId = null;
        Version++;
    }

    /// <summary>
    /// Brings back someone who left, with their new position, department and manager. The hire date is kept. The date is
    /// checked with <see cref="Termination.AcceptsRehireDate"/>.
    /// </summary>
    public void Rehire(Guid positionId, Guid departmentId, Guid? managerId)
    {
        if (!IsTerminated)
        {
            throw new InvalidOperationException("Only someone who left can be rehired.");
        }

        if (IsAnonymized)
        {
            throw new InvalidOperationException("Someone who was anonymized cannot be rehired.");
        }

        if (managerId == Id)
        {
            throw new InvalidOperationException("Nobody is their own manager.");
        }

        TerminatedOn = null;
        PositionId = positionId;
        DepartmentId = departmentId;
        ManagerId = managerId;
        Version++;
    }

    /// <summary>
    /// Removes for good whatever identifies the person, who must have left. The dates stay, so the history of the company
    /// still adds up. The document and the work email become values of their own, free of anyone and never repeated.
    /// </summary>
    /// <param name="language">The language of the company, for the name that takes the place of theirs.</param>
    public void Anonymize(string language, DateTimeOffset now)
    {
        if (!IsTerminated)
        {
            throw new InvalidOperationException("Only someone who left can be anonymized.");
        }

        if (IsAnonymized)
        {
            throw new InvalidOperationException("The employee was already anonymized.");
        }

        (FirstName, LastName) = language == "es" ? ("Empleado", "anonimizado") : ("Anonymized", "employee");
        SearchName = TextInput.Searchable($"{FirstName} {LastName}");
        DocumentNumber = $"anon-{Id:N}";
        // The domain .invalid never receives mail.
        WorkEmail = $"anon-{Id:N}@anonymized.invalid";
        Phone = PersonalEmail = Address = null;
        AnonymizedAt = now.ToUniversalTime();
        Version++;
    }

    /// <summary>Gives the employee another manager, as when theirs leaves the company.</summary>
    public void ReassignManager(Guid? managerId)
    {
        if (IsTerminated)
        {
            throw new InvalidOperationException("Someone who left cannot get a manager.");
        }

        if (managerId == Id)
        {
            throw new InvalidOperationException("Nobody is their own manager.");
        }

        ManagerId = managerId;
        Version++;
    }

    /// <summary>Replaces the data and says which fields changed. Nothing changes when any field is invalid.</summary>
    public IReadOnlyList<EmployeeChange> Edit(EmployeeDetails details)
    {
        if (IsTerminated)
        {
            throw new InvalidOperationException("Someone who left cannot be edited.");
        }

        var next = Accepted(details);

        // Only the direct case: longer loops need the rest of the company, see Hierarchy.WouldCreateCycle.
        if (next.ManagerId == Id)
        {
            throw new InvalidOperationException("Nobody is their own manager.");
        }

        var changes = new List<EmployeeChange>();

        Personal(FirstName != next.FirstName, EmployeeFields.FirstName);
        Personal(LastName != next.LastName, EmployeeFields.LastName);
        Personal(DocumentTypeId != next.DocumentTypeId, EmployeeFields.DocumentType);
        Personal(DocumentNumber != next.DocumentNumber, EmployeeFields.DocumentNumber);
        Personal(WorkEmail != next.WorkEmail, EmployeeFields.WorkEmail);
        Recorded(EmployeeFields.HireDate, Day(HireDate), Day(next.HireDate!.Value));
        Recorded(EmployeeFields.Position, PositionId.ToString(), next.PositionId.ToString());
        Recorded(EmployeeFields.Department, DepartmentId.ToString(), next.DepartmentId.ToString());
        Recorded(EmployeeFields.Manager, ManagerId?.ToString(), next.ManagerId?.ToString());
        Personal(Phone != next.Phone, EmployeeFields.Phone);
        Personal(PersonalEmail != next.PersonalEmail, EmployeeFields.PersonalEmail);
        Personal(Address != next.Address, EmployeeFields.Address);

        Apply(next);
        if (changes.Count > 0)
        {
            Version++;
        }

        return changes;

        void Personal(bool changed, string field)
        {
            if (changed)
            {
                changes.Add(new EmployeeChange(field));
            }
        }

        void Recorded(string field, string? oldValue, string? newValue)
        {
            if (oldValue != newValue)
            {
                changes.Add(new EmployeeChange(field, oldValue, newValue));
            }
        }
    }

    // The details cleaned as they are kept; throws when any field is invalid.
    private static EmployeeDetails Accepted(EmployeeDetails details)
    {
        var invalid = InvalidFields(details);
        if (invalid.Count > 0)
        {
            // Only field names: the message may be logged, and the values are personal data.
            throw new ArgumentException($"Invalid fields: {string.Join(", ", invalid)}.", nameof(details));
        }

        return details with
        {
            FirstName = TextInput.Clean(details.FirstName, MaxNameLength),
            LastName = TextInput.Clean(details.LastName, MaxNameLength),
            DocumentNumber = TextInput.CleanIdentifier(details.DocumentNumber, MaxDocumentNumberLength),
            WorkEmail = TextInput.CleanIdentifier(details.WorkEmail, MaxEmailLength),
            Phone = TextInput.Clean(details.Phone, MaxPhoneLength),
            PersonalEmail = TextInput.CleanIdentifier(details.PersonalEmail, MaxEmailLength),
            Address = TextInput.Clean(details.Address, MaxAddressLength),
        };
    }

    private void Apply(EmployeeDetails details)
    {
        FirstName = details.FirstName!;
        LastName = details.LastName!;
        SearchName = TextInput.Searchable($"{FirstName} {LastName}");
        DocumentTypeId = details.DocumentTypeId;
        DocumentNumber = details.DocumentNumber!;
        WorkEmail = details.WorkEmail!;
        HireDate = details.HireDate!.Value;
        PositionId = details.PositionId;
        DepartmentId = details.DepartmentId;
        ManagerId = details.ManagerId;
        Phone = details.Phone;
        PersonalEmail = details.PersonalEmail;
        Address = details.Address;
    }

    private static bool IsEmail(string? value) =>
        TextInput.CleanIdentifier(value, MaxEmailLength) is { } email && EmailAddresses.IsValid(email);

    private static bool IsAbsentOr(string? value, Func<string, bool> valid) =>
        string.IsNullOrWhiteSpace(value) || valid(value);

    private static string Day(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
