namespace CoreHr.Domain.Employees;

/// <summary>One time an employee left the company: the day, why, and the day they came back, if they did.</summary>
public sealed class EmployeeTermination
{
    private EmployeeTermination()
    {
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid EmployeeId { get; private set; }

    /// <summary>A calendar date, without time zone.</summary>
    public DateOnly TerminatedOn { get; private set; }

    public TerminationReason Reason { get; private set; }

    /// <summary>Null while the employee is still gone.</summary>
    public DateOnly? RehiredOn { get; private set; }

    public static EmployeeTermination Open(Guid tenantId, Guid employeeId, DateOnly terminatedOn, TerminationReason reason)
    {
        if (tenantId == Guid.Empty || employeeId == Guid.Empty)
        {
            throw new ArgumentException("A tenant and an employee are required.");
        }

        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        return new EmployeeTermination
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            EmployeeId = employeeId,
            TerminatedOn = terminatedOn,
            Reason = reason,
        };
    }

    /// <summary>Records that the employee came back on that day, which cannot be before they left.</summary>
    public void Close(DateOnly rehiredOn)
    {
        if (RehiredOn is not null)
        {
            throw new InvalidOperationException("The termination is already closed.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(rehiredOn, TerminatedOn);
        RehiredOn = rehiredOn;
    }
}
