namespace CoreHr.Domain.Employees;

/// <summary>What recording a situation did to the entries. Both are empty when an existing one was corrected, or none.</summary>
public sealed record HistoryChange(EmployeeAssignment? Added = null, EmployeeAssignment? Removed = null);

/// <summary>
/// The entries of one employee, from the hire date on. The history only grows forward: only the last entry can be
/// corrected, by recording another situation on its date.
/// </summary>
public sealed class EmploymentHistory
{
    private readonly List<EmployeeAssignment> _entries;
    private readonly DateOnly? _periodStart;
    private readonly DateOnly? _firstTerminatedOn;

    /// <param name="periodStart">The day of the last rehire, if there was one: corrections never look further back.</param>
    /// <param name="firstTerminatedOn">The day the employee first left, if they ever did: the hire date cannot pass it.</param>
    public EmploymentHistory(IEnumerable<EmployeeAssignment> entries, DateOnly? periodStart = null, DateOnly? firstTerminatedOn = null)
    {
        _periodStart = periodStart;
        _firstTerminatedOn = firstTerminatedOn;
        _entries = [.. entries.OrderBy(entry => entry.EffectiveFrom)];
        if (_entries.Count == 0)
        {
            throw new ArgumentException("A history has at least its initial entry.", nameof(entries));
        }
    }

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<EmployeeAssignment> Entries => _entries;

    private EmployeeAssignment Last => _entries[^1];

    /// <summary>Whether recording this situation would change anything.</summary>
    public bool Changes(EmploymentSituation situation) =>
        !Last.Holds(situation.PositionId, situation.DepartmentId, situation.ManagerId);

    /// <summary>
    /// Whether a change can take effect that day: from the last entry to <paramref name="today"/>. Someone not hired
    /// yet takes any date, because the change only corrects how they will start.
    /// </summary>
    public bool Accepts(DateOnly effectiveFrom, DateOnly today) =>
        NotHiredYet(today) || (effectiveFrom >= Last.EffectiveFrom && effectiveFrom <= LatestDay(today));

    /// <summary>
    /// The latest day a change can take effect: today, or the day of the last entry when that is later, which happens
    /// after a company moves its time zone west.
    /// </summary>
    public DateOnly LatestDay(DateOnly today) => today > Last.EffectiveFrom ? today : Last.EffectiveFrom;

    /// <summary>Records the situation of the employee. A situation like the current one records nothing.</summary>
    public HistoryChange Record(EmploymentSituation situation, DateOnly effectiveFrom, DateOnly today)
    {
        if (!Changes(situation))
        {
            return new HistoryChange();
        }

        if (!Accepts(effectiveFrom, today))
        {
            throw new InvalidOperationException("A change takes effect between the last entry and today.");
        }

        var last = Last;
        if (NotHiredYet(today))
        {
            last.Take(situation);

            return new HistoryChange();
        }

        if (effectiveFrom > last.EffectiveFrom)
        {
            var added = last.Next(effectiveFrom, situation);
            _entries.Add(added);

            return new HistoryChange(Added: added);
        }

        last.Take(situation);

        // Corrected back to what it already was: nothing happened on that date after all. A rehire entry stays: it
        // tells that the employee came back, whatever they came back to.
        if (_entries.Count > 1 && last.EffectiveFrom != _periodStart && _entries[^2].Holds(situation.PositionId, situation.DepartmentId, situation.ManagerId))
        {
            _entries.Remove(last);

            return new HistoryChange(Removed: last);
        }

        return new HistoryChange();
    }

    /// <summary>
    /// Records that the employee came back on <paramref name="effectiveFrom"/> with this situation. A rehire always adds
    /// its entry, even with the situation they had before. On the day of the termination it annuls it, so it is only a
    /// correction of that day.
    /// </summary>
    public HistoryChange Rehire(EmploymentSituation situation, DateOnly effectiveFrom, DateOnly terminatedOn, DateOnly today)
    {
        if (Termination.Annuls(effectiveFrom, terminatedOn))
        {
            return Record(situation, effectiveFrom, today);
        }

        if (!Termination.AcceptsRehireDate(effectiveFrom, today, terminatedOn))
        {
            throw new InvalidOperationException("A rehire takes effect between the termination and today.");
        }

        var added = Last.Next(effectiveFrom, situation);
        _entries.Add(added);

        return new HistoryChange(Added: added);
    }

    /// <summary>Whether the hire date can be this one: before the first change and not after the first termination.</summary>
    public bool CanStartOn(DateOnly hireDate) =>
        (_entries.Count == 1 || hireDate < _entries[1].EffectiveFrom) && (_firstTerminatedOn is null || hireDate <= _firstTerminatedOn);

    /// <summary>Moves the initial entry with a corrected hire date.</summary>
    public void StartOn(DateOnly hireDate)
    {
        if (!CanStartOn(hireDate))
        {
            throw new InvalidOperationException("The hire date is before the first change.");
        }

        _entries[0].MoveTo(hireDate);
    }

    private bool NotHiredYet(DateOnly today) => _entries.Count == 1 && _entries[0].EffectiveFrom > today;
}
