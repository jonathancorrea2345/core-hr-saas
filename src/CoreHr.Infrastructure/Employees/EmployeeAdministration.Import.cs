using System.Globalization;
using CoreHr.Domain;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Employees;

/// <summary>Why one cell of an imported file cannot be accepted.</summary>
public enum EmployeeImportReason
{
    Invalid,
    Unknown,
    Ambiguous,
    Duplicate,
    DuplicateInFile,
    UnknownManager,
    ReportingCycle,
}

public sealed record EmployeeImportError(int Row, string Column, EmployeeImportReason Reason);

/// <summary>
/// How many were created, or why none was: the errors of the rows, or a <see cref="Status"/> other than
/// <see cref="EmployeeStatus.Done"/> when the database refused what the rows had passed.
/// </summary>
public sealed record EmployeeImportResult(
    int Imported, IReadOnlyList<EmployeeImportError> Errors, EmployeeStatus Status = EmployeeStatus.Done);

public sealed partial class EmployeeAdministration
{
    /// <summary>
    /// Creates an employee for every row, each as <see cref="CreateAsync"/> would, or none when any row has an error.
    /// </summary>
    public async Task<EmployeeImportResult> ImportAsync(
        Guid accountId, IReadOnlyList<EmployeeCsvRow> rows, CancellationToken cancellationToken)
    {
        var companyId = CompanyId();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockCompanyAsync(cancellationToken);

        var departments = await context.Departments.AsNoTracking().ToDictionaryAsync(found => found.Id, cancellationToken);
        var positions = await context.Positions.AsNoTracking().ToDictionaryAsync(found => found.Id, cancellationToken);
        var documentTypes = await context.IdentityDocumentTypes.AsNoTracking().ToListAsync(cancellationToken);
        var departmentIds = ByName(departments.Values.Select(found => (found.Name, found.Id)));
        var positionIds = ByName(positions.Values.Select(found => (found.Name, found.Id)));
        var documentTypeIds = ByName(documentTypes.Select(found => (found.Name, found.Id)));

        var existing = await context.Employees.AsNoTracking()
            .Select(found => new { found.Id, found.DocumentTypeId, found.DocumentNumber, found.WorkEmail, found.TerminatedOn })
            .ToListAsync(cancellationToken);
        var usedDocuments = existing.Select(found => DocumentKey(found.DocumentTypeId, found.DocumentNumber)).ToHashSet();
        var usedEmails = existing.ToDictionary(found => found.WorkEmail, StringComparer.OrdinalIgnoreCase);

        var errors = new List<EmployeeImportError>();
        var candidates = rows.Select(Read).ToList();

        Repeated(candidates, candidate => candidate.Document, EmployeeCsvColumns.DocumentNumber);
        Repeated(candidates, candidate => candidate.Email?.ToUpperInvariant(), EmployeeCsvColumns.WorkEmail);
        AssignManagers();

        if (errors.Count > 0)
        {
            return new EmployeeImportResult(
                0, [.. errors.OrderBy(error => error.Row).ThenBy(error => ColumnOrder(error.Column))]);
        }

        var emails = candidates.Select(candidate => candidate.Email!.ToUpperInvariant()).ToList();
        var waiting = (await context.Accounts
                .Where(account => account.EmployeeId == null && emails.Contains(account.NormalizedEmail!))
                .ToListAsync(cancellationToken))
            .ToDictionary(account => account.NormalizedEmail!);

        var now = DateTimeOffset.UtcNow;
        foreach (var candidate in ManagersFirst(candidates))
        {
            var managerId = candidate.ManagerRow?.Employee!.Id ?? candidate.ExistingManagerId;
            var employee = Employee.Create(companyId, candidate.Details with { ManagerId = managerId }, now);
            candidate.Employee = employee;

            var situation = new EmploymentSituation(
                employee.PositionId!.Value,
                positions[employee.PositionId!.Value].Name,
                employee.DepartmentId!.Value,
                Department.PathOf(employee.DepartmentId!.Value, departments),
                employee.ManagerId);
            Register(accountId, employee, situation, waiting.GetValueOrDefault(employee.WorkEmail.ToUpperInvariant()));
        }

        var saved = await SaveAsync(cancellationToken);
        if (saved.Status != EmployeeStatus.Done)
        {
            return new EmployeeImportResult(0, [], saved.Status);
        }

        await transaction.CommitAsync(cancellationToken);

        return new EmployeeImportResult(candidates.Count, []);

        // What one row says, with everything wrong that can be told without looking at the other rows.
        Candidate Read(EmployeeCsvRow row)
        {
            var documentTypeId = Named(row, EmployeeCsvColumns.DocumentType, documentTypeIds);
            var positionId = Named(row, EmployeeCsvColumns.Position, positionIds);
            var departmentId = Named(row, EmployeeCsvColumns.Department, departmentIds);
            DateOnly? hireDate = DateOnly.TryParseExact(
                row[EmployeeCsvColumns.HireDate].Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? day
                : null;
            var details = new EmployeeDetails(
                row[EmployeeCsvColumns.FirstName],
                row[EmployeeCsvColumns.LastName],
                documentTypeId,
                row[EmployeeCsvColumns.DocumentNumber],
                row[EmployeeCsvColumns.WorkEmail],
                hireDate,
                positionId,
                departmentId,
                row[EmployeeCsvColumns.Phone],
                row[EmployeeCsvColumns.PersonalEmail],
                row[EmployeeCsvColumns.Address]);

            // The references already have their own errors, which say more than the domain can.
            var invalid = Employee.InvalidFields(details)
                .Where(field => field is not (EmployeeFields.DocumentType or EmployeeFields.Position or EmployeeFields.Department))
                .ToList();
            errors.AddRange(invalid.Select(field => new EmployeeImportError(row.Number, field, EmployeeImportReason.Invalid)));

            var candidate = new Candidate(row, details);
            if (!invalid.Contains(EmployeeFields.WorkEmail))
            {
                Employee.TryReadManagerEmail(details.WorkEmail, out var email);
                candidate.Email = email;
                if (email is not null && usedEmails.ContainsKey(email))
                {
                    errors.Add(new(row.Number, EmployeeCsvColumns.WorkEmail, EmployeeImportReason.Duplicate));
                }
            }

            if (documentTypeId != Guid.Empty && !invalid.Contains(EmployeeFields.DocumentNumber))
            {
                candidate.Document = DocumentKey(documentTypeId, Employee.CleanDocumentNumber(details.DocumentNumber)!);
                if (usedDocuments.Contains(candidate.Document))
                {
                    errors.Add(new(row.Number, EmployeeCsvColumns.DocumentNumber, EmployeeImportReason.Duplicate));
                }
            }

            return candidate;
        }

        // The id of what the cell names, or the empty one after reporting why there is none.
        Guid Named(EmployeeCsvRow row, string column, ILookup<string, Guid> ids)
        {
            var key = NameKey.Of(row[column]);
            var found = key is null ? [] : ids[key].ToList();
            if (found.Count == 1)
            {
                return found[0];
            }

            var reason = string.IsNullOrWhiteSpace(row[column]) ? EmployeeImportReason.Invalid
                : found.Count == 0 ? EmployeeImportReason.Unknown
                : EmployeeImportReason.Ambiguous;
            errors.Add(new(row.Number, column, reason));

            return Guid.Empty;
        }

        void Repeated(List<Candidate> all, Func<Candidate, string?> keyOf, string column)
        {
            errors.AddRange(all
                .Where(candidate => keyOf(candidate) is not null)
                .GroupBy(keyOf)
                .Where(same => same.Count() > 1)
                .SelectMany(same => same)
                .Select(candidate => new EmployeeImportError(candidate.Row.Number, column, EmployeeImportReason.DuplicateInFile)));
        }

        // A manager is an active employee or another row. Nobody who exists reports to a row, so only rows can loop.
        void AssignManagers()
        {
            var byEmail = candidates
                .Where(candidate => candidate.Email is not null)
                .GroupBy(candidate => candidate.Email!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(same => same.Key, same => same.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var candidate in candidates)
            {
                var readable = Employee.TryReadManagerEmail(candidate.Row[EmployeeCsvColumns.ManagerEmail], out var manager);
                if (readable && manager is null)
                {
                    continue;
                }

                if (manager is not null && string.Equals(manager, candidate.Email, StringComparison.OrdinalIgnoreCase))
                {
                    candidate.ManagerRow = candidate;
                }
                else if (manager is not null && usedEmails.TryGetValue(manager, out var found) && found.TerminatedOn is null)
                {
                    candidate.ExistingManagerId = found.Id;
                }
                else if (manager is not null && byEmail.TryGetValue(manager, out var other))
                {
                    candidate.ManagerRow = other;
                }
                else
                {
                    errors.Add(new(candidate.Row.Number, EmployeeCsvColumns.ManagerEmail, EmployeeImportReason.UnknownManager));
                }
            }

            errors.AddRange(candidates
                .Where(IsInACycle)
                .Select(candidate => new EmployeeImportError(
                    candidate.Row.Number, EmployeeCsvColumns.ManagerEmail, EmployeeImportReason.ReportingCycle)));
        }
    }

    // Whether following the managers of a row leads back to it. Being under a loop is not being part of it.
    private static bool IsInACycle(Candidate candidate)
    {
        var seen = new HashSet<Candidate>();
        for (var manager = candidate.ManagerRow; manager is not null && seen.Add(manager); manager = manager.ManagerRow)
        {
            if (manager == candidate)
            {
                return true;
            }
        }

        return false;
    }

    // Each row after the one it reports to, so the manager already has an id. Only for rows without cycles.
    private static IEnumerable<Candidate> ManagersFirst(IEnumerable<Candidate> candidates)
    {
        var placed = new HashSet<Candidate>();
        foreach (var candidate in candidates)
        {
            var chain = new Stack<Candidate>();
            for (var current = candidate; current is not null && placed.Add(current); current = current.ManagerRow)
            {
                chain.Push(current);
            }

            while (chain.Count > 0)
            {
                yield return chain.Pop();
            }
        }
    }

    private static ILookup<string, Guid> ByName(IEnumerable<(string Name, Guid Id)> named) =>
        named.ToLookup(found => NameKey.Of(found.Name)!, found => found.Id);

    // Compared as the unique index does.
    private static string DocumentKey(Guid documentTypeId, string number) => $"{documentTypeId}:{number.ToLowerInvariant()}";

    private static int ColumnOrder(string column) => EmployeeCsvColumns.All.TakeWhile(name => name != column).Count();

    private sealed class Candidate(EmployeeCsvRow row, EmployeeDetails details)
    {
        public EmployeeCsvRow Row { get; } = row;

        public EmployeeDetails Details { get; } = details;

        /// <summary>The work email as it will be kept, when it is valid.</summary>
        public string? Email { get; set; }

        public string? Document { get; set; }

        public Candidate? ManagerRow { get; set; }

        public Guid? ExistingManagerId { get; set; }

        public Employee? Employee { get; set; }
    }
}
