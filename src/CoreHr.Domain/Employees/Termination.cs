namespace CoreHr.Domain.Employees;

/// <summary>Why an employee left the company.</summary>
public enum TerminationReason
{
    Resignation,
    Dismissal,
    ContractEnd,
    Retirement,
    Death,
    Other,
}

/// <summary>The rules for terminating an employee: which date is acceptable and who takes over their direct reports.</summary>
public static class Termination
{
    /// <summary>Reads a reason by its name in lower case with underscores, as the API names them.</summary>
    public static bool TryReadReason(string? typed, out TerminationReason reason)
    {
        (var known, reason) = typed switch
        {
            "resignation" => (true, TerminationReason.Resignation),
            "dismissal" => (true, TerminationReason.Dismissal),
            "contract_end" => (true, TerminationReason.ContractEnd),
            "retirement" => (true, TerminationReason.Retirement),
            "death" => (true, TerminationReason.Death),
            "other" => (true, TerminationReason.Other),
            _ => (false, default(TerminationReason)),
        };

        return known;
    }

    /// <summary>Whether an employee who left on <paramref name="terminatedOn"/> can be rehired on <paramref name="date"/>.</summary>
    public static bool AcceptsRehireDate(DateOnly date, DateOnly today, DateOnly terminatedOn) =>
        date >= terminatedOn && date <= today;

    /// <summary>A rehire dated on the termination undoes it, as when it was recorded for the wrong person.</summary>
    public static bool Annuls(DateOnly rehiredOn, DateOnly terminatedOn) => rehiredOn == terminatedOn;

    /// <summary>The name of a reason as the API gives it: lower case with underscores.</summary>
    public static string NameOf(TerminationReason reason) => reason switch
    {
        TerminationReason.Resignation => "resignation",
        TerminationReason.Dismissal => "dismissal",
        TerminationReason.ContractEnd => "contract_end",
        TerminationReason.Retirement => "retirement",
        TerminationReason.Death => "death",
        _ => "other",
    };

    /// <summary>
    /// Whether the termination can take effect on <paramref name="date"/>: not in the future, not before the hire date,
    /// not before the last entry of the history and not before the last change of the direct reports.
    /// Someone who has not started yet takes no date.
    /// </summary>
    public static bool AcceptsDate(
        DateOnly date, DateOnly today, DateOnly hireDate, EmploymentHistory history, DateOnly? lastReportChange)
    {
        ArgumentNullException.ThrowIfNull(history);

        return hireDate <= today
            && date <= today
            && date >= hireDate
            && date >= history.Entries[^1].EffectiveFrom
            && (lastReportChange is null || date >= lastReportChange);
    }

    /// <summary>
    /// Whether <paramref name="newManagerId"/> can take the direct reports of <paramref name="leavingId"/>: anyone but
    /// who leaves and who depends on one of the reports, which would close a loop. One of the reports is fine.
    /// <paramref name="parentOf"/> answers the manager of anyone, or null when they have none.
    /// </summary>
    public static bool CanReassignTo(
        Guid leavingId, IReadOnlyCollection<Guid> reportIds, Guid newManagerId, Func<Guid, Guid?> parentOf)
    {
        ArgumentNullException.ThrowIfNull(reportIds);
        ArgumentNullException.ThrowIfNull(parentOf);

        if (newManagerId == leavingId)
        {
            return false;
        }

        // A report reports to who leaves, so nothing above it can be one of the other reports.
        if (reportIds.Contains(newManagerId))
        {
            return true;
        }

        var visited = new HashSet<Guid> { newManagerId };
        for (var current = parentOf(newManagerId); current is { } id; current = parentOf(id))
        {
            if (reportIds.Contains(id))
            {
                return false;
            }

            // Data that already loops by itself would never end: it cannot hold a valid new manager.
            if (!visited.Add(id))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The new manager of each direct report. A third party takes all of them. One of the reports takes the manager of
    /// who leaves (none, if they had none) and the rest report to them.
    /// </summary>
    public static IReadOnlyDictionary<Guid, Guid?> Reassign(
        Guid leavingId, Guid? leavingManagerId, IReadOnlyCollection<Guid> reportIds, Guid newManagerId, Func<Guid, Guid?> parentOf)
    {
        if (!CanReassignTo(leavingId, reportIds, newManagerId, parentOf))
        {
            throw new InvalidOperationException("The new manager cannot take the reports.");
        }

        return reportIds.ToDictionary(
            report => report,
            report => report == newManagerId ? leavingManagerId : (Guid?)newManagerId);
    }
}
