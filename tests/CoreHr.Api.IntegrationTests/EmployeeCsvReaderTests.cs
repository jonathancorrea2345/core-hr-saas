using System.Text;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.IntegrationTests;

/// <summary>The CSV of employees is turned into numbered rows, or refused as a whole.</summary>
public sealed class EmployeeCsvReaderTests
{
    private const string Header =
        "first_name,last_name,document_type,document_number,work_email,hire_date,position,department,manager_email,phone,personal_email,address";

    private const string Ana = "Ana,Perez,Passport,A1,ana@andina.example,2026-03-01,Analyst,Sales,,,,";

    [Fact]
    public void The_limit_the_web_checks_is_the_one_the_reader_applies() =>
        Assert.Equal(EmployeeCsvReader.MaxBytes, CoreHr.Contracts.Employees.EmployeeImportLimits.MaxBytes);

    [Fact]
    public void A_row_is_read_by_column_name_and_numbered_from_two()
    {
        var file = Read($"{Header}\n{Ana}\n");

        Assert.Null(file.Error);
        var row = Assert.Single(file.Rows);
        Assert.Equal(2, row.Number);
        Assert.Equal("Ana", row[EmployeeCsvColumns.FirstName]);
        Assert.Equal("ana@andina.example", row[EmployeeCsvColumns.WorkEmail]);
        Assert.Equal("Sales", row[EmployeeCsvColumns.Department]);
        Assert.Equal("", row[EmployeeCsvColumns.Address]);
    }

    [Fact]
    public void Columns_may_come_in_any_order()
    {
        var file = Read(
            "address,personal_email,phone,manager_email,department,position,hire_date,work_email,document_number,document_type,last_name,first_name\n"
            + ",,,,Sales,Analyst,2026-03-01,ana@andina.example,A1,Passport,Perez,Ana");

        Assert.Equal("Ana", Assert.Single(file.Rows)[EmployeeCsvColumns.FirstName]);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Windows_and_unix_line_breaks_are_accepted_with_or_without_the_last_one(string newline)
    {
        var withLast = Read($"{Header}{newline}{Ana}{newline}{Ana}{newline}");
        var withoutLast = Read($"{Header}{newline}{Ana}{newline}{Ana}");

        Assert.Equal([2, 3], withLast.Rows.Select(row => row.Number));
        Assert.Equal([2, 3], withoutLast.Rows.Select(row => row.Number));
        Assert.Equal("", withLast.Rows[0][EmployeeCsvColumns.Address]);
    }

    [Fact]
    public void The_utf8_byte_order_mark_is_accepted()
    {
        var file = EmployeeCsvReader.Read([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes($"{Header}\n{Ana}")]);

        Assert.Null(file.Error);
        Assert.Equal("Ana", Assert.Single(file.Rows)[EmployeeCsvColumns.FirstName]);
    }

    [Fact]
    public void Quoted_text_keeps_commas_quotes_and_line_breaks_and_counts_as_one_row()
    {
        var file = Read($"{Header}\nAna,Perez,Passport,A1,ana@andina.example,2026-03-01,Analyst,Sales,,,,\"Calle 1, \"\"B\"\"\r\nPiso 2\"\n{Ana}");

        Assert.Equal("Calle 1, \"B\"\r\nPiso 2", file.Rows[0][EmployeeCsvColumns.Address]);
        Assert.Equal([2, 3], file.Rows.Select(row => row.Number));
    }

    [Fact]
    public void Text_that_looks_like_a_formula_is_kept_as_written()
    {
        var file = Read($"{Header}\n=1+1,+Perez,Passport,A1,ana@andina.example,2026-03-01,Analyst,Sales,,,,@home");

        var row = Assert.Single(file.Rows);
        Assert.Equal(("=1+1", "+Perez", "@home"), (row[EmployeeCsvColumns.FirstName], row[EmployeeCsvColumns.LastName], row[EmployeeCsvColumns.Address]));
    }

    [Fact]
    public void Blank_rows_are_ignored_but_still_counted_in_the_numbering()
    {
        var file = Read($"{Header}\n\n{Ana}\n,,,,,,,,,,,\n   \n{Ana}\n\n");

        Assert.Null(file.Error);
        Assert.Equal([3, 6], file.Rows.Select(row => row.Number));
    }

    [Fact]
    public void A_missing_header_is_named()
    {
        var file = Read($"{Header.Replace(",hire_date", "")}\n");

        Assert.Equal((EmployeeCsvError.MissingHeader, "hire_date"), (file.Error, file.Header));
        Assert.Empty(file.Rows);
    }

    [Theory]
    [InlineData(",salary", "salary")]
    [InlineData(",first_name", "first_name")]
    [InlineData(",", "")]
    public void An_unknown_or_repeated_header_is_named(string extra, string named)
    {
        var file = Read($"{Header}{extra}\n");

        Assert.Equal((EmployeeCsvError.UnknownHeader, named), (file.Error, file.Header));
    }

    [Fact]
    public void Headers_must_be_written_exactly()
    {
        var file = Read($"{Header.Replace("first_name", "First_Name")}\n{Ana}");

        Assert.Equal((EmployeeCsvError.UnknownHeader, "First_Name"), (file.Error, file.Header));
    }

    [Theory]
    [InlineData("")]
    [InlineData(Header)]
    [InlineData(Header + "\n\n,,,,,,,,,,,\n")]
    public void A_file_without_data_rows_is_refused(string text)
    {
        Assert.Equal(EmployeeCsvError.NoRows, Read(text).Error);
    }

    [Fact]
    public void A_thousand_rows_are_accepted_and_one_more_is_not()
    {
        var thousand = Header + string.Concat(Enumerable.Repeat($"\n{Ana}", EmployeeCsvReader.MaxRows));

        Assert.Equal(1000, Read(thousand).Rows.Count);

        var more = Read($"{thousand}\n{Ana}");
        Assert.Equal(EmployeeCsvError.TooManyRows, more.Error);
        Assert.Empty(more.Rows);
    }

    [Fact]
    public void A_file_over_one_megabyte_is_refused()
    {
        var content = new byte[EmployeeCsvReader.MaxBytes + 1];

        Assert.Equal(1024 * 1024, EmployeeCsvReader.MaxBytes);
        Assert.Equal(EmployeeCsvError.TooLarge, EmployeeCsvReader.Read(content).Error);
    }

    [Fact]
    public void Content_that_is_not_utf8_is_refused()
    {
        var content = Encoding.Latin1.GetBytes($"{Header}\n{Ana.Replace("Perez", "Pérez")}");

        Assert.Equal(EmployeeCsvError.NotUtf8, EmployeeCsvReader.Read(content).Error);
    }

    [Theory]
    [InlineData("\"Ana,Perez,Passport,A1,ana@andina.example,2026-03-01,Analyst,Sales,,,,")]
    [InlineData("\"Ana\"x,Perez,Passport,A1,ana@andina.example,2026-03-01,Analyst,Sales,,,,")]
    [InlineData("A\"na,Perez,Passport,A1,ana@andina.example,2026-03-01,Analyst,Sales,,,,")]
    [InlineData("Ana,Perez")]
    [InlineData(Ana + ",extra")]
    public void A_row_that_is_not_well_formed_refuses_the_file_and_says_which(string broken)
    {
        var file = Read($"{Header}\n{Ana}\n{broken}");

        Assert.Equal((EmployeeCsvError.Malformed, (int?)3), (file.Error, file.Row));
        Assert.Empty(file.Rows);
    }

    [Fact]
    public void Blank_rows_above_the_headers_are_ignored_and_counted_too()
    {
        var file = Read($"\n,,,\n{Header}\n{Ana}");

        Assert.Null(file.Error);
        Assert.Equal(4, Assert.Single(file.Rows).Number);
    }

    [Fact]
    public void A_file_without_headers_does_not_give_back_its_data()
    {
        var file = Read(Ana);

        Assert.Equal((EmployeeCsvError.MissingHeader, "first_name"), (file.Error, file.Header));
    }

    [Fact]
    public void A_very_long_unknown_header_is_cut_short()
    {
        var file = Read($"{Header},{new string('x', 500)}\n");

        Assert.Equal((EmployeeCsvError.UnknownHeader, new string('x', 50)), (file.Error, file.Header));
    }

    [Fact]
    public void A_carriage_return_on_its_own_is_not_a_line_break_and_refuses_the_file()
    {
        var file = Read($"{Header}\r{Ana}\r");

        Assert.Equal((EmployeeCsvError.Malformed, (int?)1, (string?)null), (file.Error, file.Row, file.Header));
    }

    private static EmployeeCsvFile Read(string text) => EmployeeCsvReader.Read(Encoding.UTF8.GetBytes(text));
}
