namespace CoreHr.Contracts.Employees;

/// <summary>How many employees an import created.</summary>
public sealed record EmployeeImportResponse(int Imported);

/// <summary>
/// Why one cell kept the file from being imported. <see cref="Row"/> is the one a spreadsheet shows,
/// <see cref="Column"/> a header of the file and <see cref="Reason"/> one of <see cref="EmployeeImportReasons"/>.
/// The content of the cell is never sent back.
/// </summary>
public sealed record EmployeeImportRowError(int Row, string Column, string Reason);

/// <summary>
/// The problem answered when nothing was imported. <see cref="Errors"/> comes with
/// <see cref="EmployeeImportProblem.RowsTitle"/>, <see cref="Header"/> with a header title and <see cref="Row"/> with
/// <see cref="EmployeeImportProblem.MalformedTitle"/>.
/// </summary>
public sealed record EmployeeImportRejection(
    string Title, IReadOnlyList<EmployeeImportRowError>? Errors = null, string? Header = null, int? Row = null);

public static class EmployeeImportReasons
{
    /// <summary>Missing, or not written as the column requires.</summary>
    public const string Invalid = "invalid";

    /// <summary>The company has no position, department or document type with that name.</summary>
    public const string Unknown = "unknown";

    /// <summary>More than one has that name.</summary>
    public const string Ambiguous = "ambiguous";

    /// <summary>An employee of the company already has it.</summary>
    public const string Duplicate = "duplicate";

    public const string DuplicateInFile = "duplicate_in_file";

    /// <summary>Nobody active in the company or in the file has that work email.</summary>
    public const string UnknownManager = "unknown_manager";

    public const string ReportingCycle = "reporting_cycle";
}

public static class EmployeeImportProblem
{
    public const string RowsTitle = "Some rows are not valid, so nothing was imported.";

    public const string TooLargeTitle = "The file is larger than 1 MB.";

    public const string NotUtf8Title = "The file is not UTF-8 text.";

    public const string MalformedTitle = "A row of the file is not well formed.";

    public const string MissingHeaderTitle = "A column of the template is missing.";

    public const string UnknownHeaderTitle = "The file has a column that the template does not have.";

    public const string NoRowsTitle = "The file has no employees.";

    public const string TooManyRowsTitle = "The file has more than 1,000 employees.";

    /// <summary>What the rows refer to changed at the same moment; uploading the file again is enough.</summary>
    public const string ChangedTitle = "Something changed while the file was imported. Upload it again.";
}
