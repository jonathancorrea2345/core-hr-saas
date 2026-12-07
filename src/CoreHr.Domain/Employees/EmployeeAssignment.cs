namespace CoreHr.Domain.Employees;

/// <summary>
/// The position, department and manager of an employee at one moment, with the names the position and department had
/// then, so renaming or deleting them later does not rewrite the past.
/// </summary>
public sealed record EmploymentSituation(
    Guid PositionId, string PositionName, Guid DepartmentId, string DepartmentPath, Guid? ManagerId);

/// <summary>One entry of the history of an employee: a situation and the day it took effect.</summary>
public sealed class EmployeeAssignment
{
    private EmployeeAssignment()
    {
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid EmployeeId { get; private set; }

    /// <summary>A calendar date, without time zone.</summary>
    public DateOnly EffectiveFrom { get; private set; }

    public Guid PositionId { get; private set; }

    public string PositionName { get; private set; } = string.Empty;

    public Guid DepartmentId { get; private set; }

    public string DepartmentPath { get; private set; } = string.Empty;

    public Guid? ManagerId { get; private set; }

    /// <summary>The entry every employee starts with, in effect from the hire date.</summary>
    public static EmployeeAssignment Initial(Guid tenantId, Guid employeeId, DateOnly hireDate, EmploymentSituation situation)
    {
        if (tenantId == Guid.Empty || employeeId == Guid.Empty)
        {
            throw new ArgumentException("A tenant and an employee are required.");
        }

        var entry = new EmployeeAssignment
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            EmployeeId = employeeId,
            EffectiveFrom = hireDate,
        };
        entry.Take(situation);

        return entry;
    }

    // The entry that comes after this one, for the same employee.
    internal EmployeeAssignment Next(DateOnly effectiveFrom, EmploymentSituation situation) =>
        Initial(TenantId, EmployeeId, effectiveFrom, situation);

    // Only the ids tell situations apart: a renamed position is still the same one.
    internal bool Holds(Guid positionId, Guid departmentId, Guid? managerId) =>
        PositionId == positionId && DepartmentId == departmentId && ManagerId == managerId;

    // A name is taken only with its position or department: correcting something else must not rewrite what they were
    // called back then.
    internal void Take(EmploymentSituation situation)
    {
        if (PositionId != situation.PositionId)
        {
            PositionId = situation.PositionId;
            PositionName = situation.PositionName;
        }

        if (DepartmentId != situation.DepartmentId)
        {
            DepartmentId = situation.DepartmentId;
            DepartmentPath = situation.DepartmentPath;
        }

        ManagerId = situation.ManagerId;
    }

    internal void MoveTo(DateOnly effectiveFrom) => EffectiveFrom = effectiveFrom;
}
