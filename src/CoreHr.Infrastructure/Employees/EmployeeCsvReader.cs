using System.Text;

namespace CoreHr.Infrastructure.Employees;

/// <summary>The columns of the CSV of employees.</summary>
public static class EmployeeCsvColumns
{
    public const string FirstName = "first_name";
    public const string LastName = "last_name";
    public const string DocumentType = "document_type";
    public const string DocumentNumber = "document_number";
    public const string WorkEmail = "work_email";
    public const string HireDate = "hire_date";
    public const string Position = "position";
    public const string Department = "department";
    public const string ManagerEmail = "manager_email";
    public const string Phone = "phone";
    public const string PersonalEmail = "personal_email";
    public const string Address = "address";

    /// <summary>All of them, in the order of the template.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        FirstName, LastName, DocumentType, DocumentNumber, WorkEmail, HireDate,
        Position, Department, ManagerEmail, Phone, PersonalEmail, Address,
    ];
}

/// <summary>Why a file cannot be read at all.</summary>
public enum EmployeeCsvError
{
    TooLarge,
    NotUtf8,
    Malformed,
    MissingHeader,
    UnknownHeader,
    NoRows,
    TooManyRows,
}

/// <summary>One data row. <see cref="Number"/> is the one a spreadsheet shows: the headers are row 1.</summary>
public sealed class EmployeeCsvRow(int number, IReadOnlyDictionary<string, string> values)
{
    public int Number { get; } = number;

    /// <summary>The text of a column, exactly as written; empty when the cell is empty.</summary>
    public string this[string column] => values[column];
}

/// <summary>
/// The rows of a file, or why it was refused, in which case there are none. <see cref="Header"/> names the header at fault
/// and <see cref="Row"/> the row that is not well formed.
/// </summary>
public sealed record EmployeeCsvFile(
    IReadOnlyList<EmployeeCsvRow> Rows, EmployeeCsvError? Error = null, string? Header = null, int? Row = null);

/// <summary>
/// Reads the CSV of employees: UTF-8, with or without byte order mark, comma separated, quoted as RFC 4180 says, with
/// Windows or Unix line breaks. It only splits the text; what each value must look like is decided where employees are made.
/// </summary>
public static class EmployeeCsvReader
{
    /// <summary>The largest file accepted: 1 MB.</summary>
    public const int MaxBytes = 1024 * 1024;

    /// <summary>The most data rows one file may have, not counting the headers or blank rows.</summary>
    public const int MaxRows = 1000;

    // An unknown header is named back only this far.
    private const int MaxHeaderNameLength = 50;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static EmployeeCsvFile Read(byte[] content)
    {
        if (content.Length > MaxBytes)
        {
            return Refused(EmployeeCsvError.TooLarge);
        }

        string text;
        try
        {
            ReadOnlySpan<byte> bytes = content;
            text = StrictUtf8.GetString(bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[Encoding.UTF8.Preamble.Length..] : bytes);
        }
        catch (DecoderFallbackException)
        {
            return Refused(EmployeeCsvError.NotUtf8);
        }

        // The headers are the first row that is not blank.
        var position = 0;
        var number = 0;
        List<string> headers;
        do
        {
            if (position == text.Length)
            {
                return Refused(EmployeeCsvError.NoRows);
            }

            number++;
            if (!TryReadRecord(text, ref position, out headers))
            {
                return new EmployeeCsvFile([], EmployeeCsvError.Malformed, Row: number);
            }
        }
        while (headers.TrueForAll(string.IsNullOrWhiteSpace));

        // A first row without a single known name is data, not headers, and none of it is given back.
        if (!headers.Exists(EmployeeCsvColumns.All.Contains))
        {
            return new EmployeeCsvFile([], EmployeeCsvError.MissingHeader, Header: EmployeeCsvColumns.All[0]);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var header in headers)
        {
            // A repeated header is as unknown as a strange one: there is no telling which of the two counts.
            if (!EmployeeCsvColumns.All.Contains(header) || !seen.Add(header))
            {
                return new EmployeeCsvFile(
                    [], EmployeeCsvError.UnknownHeader, Header: header[..Math.Min(header.Length, MaxHeaderNameLength)]);
            }
        }

        if (EmployeeCsvColumns.All.FirstOrDefault(column => !seen.Contains(column)) is { } missing)
        {
            return new EmployeeCsvFile([], EmployeeCsvError.MissingHeader, Header: missing);
        }

        var rows = new List<EmployeeCsvRow>();
        while (position < text.Length)
        {
            number++;
            if (!TryReadRecord(text, ref position, out var fields))
            {
                return new EmployeeCsvFile([], EmployeeCsvError.Malformed, Row: number);
            }

            if (fields.TrueForAll(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (fields.Count != headers.Count)
            {
                return new EmployeeCsvFile([], EmployeeCsvError.Malformed, Row: number);
            }

            if (rows.Count == MaxRows)
            {
                return Refused(EmployeeCsvError.TooManyRows);
            }

            rows.Add(new EmployeeCsvRow(number, headers.Zip(fields).ToDictionary(pair => pair.First, pair => pair.Second)));
        }

        return rows.Count == 0 ? Refused(EmployeeCsvError.NoRows) : new EmployeeCsvFile(rows);
    }

    private static EmployeeCsvFile Refused(EmployeeCsvError error) => new([], error);

    // Reads the fields up to the next line break that is not between quotes, and leaves the position after it.
    private static bool TryReadRecord(string text, ref int position, out List<string> fields)
    {
        fields = [];
        var field = new StringBuilder();
        while (true)
        {
            field.Clear();
            if (position < text.Length && text[position] == '"')
            {
                position++;
                while (true)
                {
                    if (position == text.Length)
                    {
                        return false;
                    }

                    var character = text[position++];
                    if (character != '"')
                    {
                        field.Append(character);
                    }
                    else if (position < text.Length && text[position] == '"')
                    {
                        // Two quotes inside quoted text are one.
                        field.Append('"');
                        position++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
            else
            {
                while (position < text.Length && text[position] != ',' && !AtLineBreak(text, position))
                {
                    // A quote in the middle of a field, or a carriage return that is not part of a line break.
                    if (text[position] is '"' or '\r')
                    {
                        return false;
                    }

                    field.Append(text[position++]);
                }
            }

            fields.Add(field.ToString());
            if (position == text.Length)
            {
                return true;
            }

            if (text[position] == ',')
            {
                position++;
                continue;
            }

            if (!AtLineBreak(text, position))
            {
                // Something follows the closing quote.
                return false;
            }

            position += text[position] == '\r' ? 2 : 1;

            return true;
        }
    }

    private static bool AtLineBreak(string text, int position) =>
        text[position] == '\n' || (text[position] == '\r' && position + 1 < text.Length && text[position + 1] == '\n');
}
