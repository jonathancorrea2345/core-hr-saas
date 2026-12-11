using System.Net;
using System.Text.RegularExpressions;
using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Tests;

public partial class EmployeeImportPageTests
{
    private const string Hr = "hr@andina.example";
    private const string Employee = "employee@andina.example";
    private const string Manager = "manager@andina.example";
    private const string Admin = "admin@andina.example";
    private const string Platform = "platform@corehr.example";
    private const string Page = "/employees/import";

    private static readonly byte[] Csv = "first_name,last_name\r\nAna,Gomez\r\n"u8.ToArray();

    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, byte[]? file, string pagePath = Page, bool withToken = true)
    {
        var page = await WebHarness.GetAsync(client, pagePath);
        var content = new MultipartFormDataContent { { new StringContent("employee-import"), "_handler" } };
        if (withToken)
        {
            content.Add(new StringContent(AntiforgeryToken().Match(page).Groups[1].Value), "__RequestVerificationToken");
        }

        if (file is not null)
        {
            content.Add(new ByteArrayContent(file), "file", "employees.csv");
        }

        return await client.PostAsync(Page, content);
    }

    private static async Task<string> TextOf(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("en", "Import employees", "Download the template", "CSV file")]
    [InlineData("es", "Importar empleados", "Descargar la plantilla", "Archivo CSV")]
    public async Task The_screen_offers_the_template_and_asks_for_the_file(
        string language, string title, string template, string file)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, Page);

        Assert.Contains(title, page);
        Assert.Contains(template, page);
        Assert.Contains(file, page);
        Assert.Matches("<a[^>]*href=\"/employees/import/template\"", page);
        Assert.Contains("enctype=\"multipart/form-data\"", page);
        Assert.Matches("<input[^>]*type=\"file\"[^>]*name=\"file\"", page);
        Assert.Null(web.State.LastImport);
    }

    [Theory]
    [InlineData("en", "Imported employees: 3.")]
    [InlineData("es", "Empleados importados: 3.")]
    public async Task A_valid_file_is_sent_to_the_api_as_it_is_and_the_screen_says_how_many_came_in(
        string language, string imported)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, language);

        var response = await UploadAsync(client, Csv);

        // Answered with a redirect, so reloading the result shows it again instead of sending the file once more.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/employees/import?imported=3", response.Headers.Location!.PathAndQuery);
        var page = await WebHarness.GetAsync(client, response.Headers.Location.PathAndQuery);

        Assert.Equal(Csv, web.State.LastImport);
        Assert.Contains(imported, page);
        Assert.DoesNotContain("error-table", page);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("many")]
    [InlineData("%2B5")]
    [InlineData("99999999999")]
    public async Task A_count_that_is_not_a_positive_number_shows_no_result(string count)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"{Page}?imported={count}");

        Assert.DoesNotContain("Imported employees", page);
        Assert.Contains("Import employees", page);
    }

    [Theory]
    [InlineData("en", "Nothing was imported.", "Row", "Column", "Reason", "Missing or not written correctly.", "An employee already has it.")]
    [InlineData("es", "No se importó nada.", "Fila", "Columna", "Motivo", "Falta o no está bien escrito.", "Ya lo tiene un empleado.")]
    public async Task Row_errors_are_shown_in_a_table_and_nothing_was_imported(
        string language, string nothing, string row, string column, string reason, string invalid, string duplicate)
    {
        await using var web = new WebHarness();
        web.State.ImportAnswer = HttpStatusCode.BadRequest;
        web.State.ImportBody = new EmployeeImportRejection(
            EmployeeImportProblem.RowsTitle,
            [
                new(3, "hire_date", EmployeeImportReasons.Invalid),
                new(7, "work_email", EmployeeImportReasons.Duplicate),
            ]);
        var client = await web.SignedInAsync(Hr, language);

        var page = await TextOf(await UploadAsync(client, Csv));

        Assert.Contains(nothing, page);
        Assert.All(new[] { row, column, reason }, header => Assert.Matches($"<th[^>]*>{header}</th>", page));
        Assert.Matches($"<td>3</td>\\s*<td>hire_date</td>\\s*<td>{Regex.Escape(invalid)}</td>", page);
        Assert.Matches($"<td>7</td>\\s*<td>work_email</td>\\s*<td>{Regex.Escape(duplicate)}</td>", page);
        Assert.Matches("<div class=\"error-frame\"", page);
    }

    [Theory]
    [InlineData(EmployeeImportReasons.Unknown, "The company has nothing with that name.")]
    [InlineData(EmployeeImportReasons.Ambiguous, "More than one has that name.")]
    [InlineData(EmployeeImportReasons.DuplicateInFile, "It is repeated in the file.")]
    [InlineData(EmployeeImportReasons.UnknownManager, "No active employee and no row of the file has that work email.")]
    [InlineData(EmployeeImportReasons.ReportingCycle, "The reporting line would be circular.")]
    public async Task Every_reason_of_the_api_has_its_own_words(string code, string words)
    {
        await using var web = new WebHarness();
        web.State.ImportAnswer = HttpStatusCode.BadRequest;
        web.State.ImportBody = new EmployeeImportRejection(EmployeeImportProblem.RowsTitle, [new(2, "department", code)]);
        var client = await web.SignedInAsync(Hr);

        var page = await TextOf(await UploadAsync(client, Csv));

        Assert.Contains(words, page);
    }

    [Theory]
    [InlineData(EmployeeImportProblem.NotUtf8Title, null, null, "The file is not UTF-8 text.")]
    [InlineData(EmployeeImportProblem.MalformedTitle, null, 4, "Row 4 of the file is not well formed.")]
    [InlineData(EmployeeImportProblem.MissingHeaderTitle, "hire_date", null, "The file lacks the column “hire_date” of the template.")]
    [InlineData(EmployeeImportProblem.UnknownHeaderTitle, "salary", null, "The template does not have the column “salary”.")]
    [InlineData(EmployeeImportProblem.UnknownHeaderTitle, null, null, "The file has a column that the template does not have.")]
    [InlineData(EmployeeImportProblem.UnknownHeaderTitle, "", null, "The file has a column that the template does not have.")]
    [InlineData("Bad Request", null, null, "The file was not accepted.")]
    [InlineData(null, null, null, "The file was not accepted.")]
    [InlineData(EmployeeImportProblem.NoRowsTitle, null, null, "The file has no employees.")]
    [InlineData(EmployeeImportProblem.TooManyRowsTitle, null, null, "The file has more than 1,000 employees.")]
    public async Task A_file_the_api_cannot_read_is_explained(string? title, string? header, int? row, string message)
    {
        await using var web = new WebHarness();
        web.State.ImportAnswer = HttpStatusCode.BadRequest;
        web.State.ImportBody = new EmployeeImportRejection(title!, Header: header, Row: row);
        var client = await web.SignedInAsync(Hr);

        var page = await TextOf(await UploadAsync(client, Csv));

        Assert.Contains(message, page);
        Assert.Contains("Nothing was imported.", page);
        Assert.DoesNotContain("error-table", page);
    }

    [Theory]
    [InlineData("en", "Something changed while the file was imported. Upload it again.")]
    [InlineData("es", "Algo cambió mientras se importaba el archivo. Vuelve a subirlo.")]
    public async Task A_change_at_the_same_moment_asks_to_upload_again(string language, string message)
    {
        await using var web = new WebHarness();
        web.State.ImportAnswer = HttpStatusCode.Conflict;
        web.State.ImportBody = new EmployeeImportRejection(EmployeeImportProblem.ChangedTitle);
        var client = await web.SignedInAsync(Hr, language);

        var page = await TextOf(await UploadAsync(client, Csv));

        Assert.Contains(message, page);
    }

    [Theory]
    [InlineData(EmployeeProblem.DuplicateDocumentTitle)]
    [InlineData(EmployeeProblem.DuplicateWorkEmailTitle)]
    public async Task A_duplicate_that_appeared_at_the_same_moment_also_asks_to_upload_again(string title)
    {
        await using var web = new WebHarness();
        web.State.ImportAnswer = HttpStatusCode.Conflict;
        web.State.ImportBody = new EmployeeImportRejection(title);
        var client = await web.SignedInAsync(Hr);

        var page = await TextOf(await UploadAsync(client, Csv));

        Assert.Contains("Something changed while the file was imported. Upload it again.", page);
    }

    // A second click would send the file again, and its answer would call every employee a duplicate.
    [Fact]
    public async Task The_button_sends_the_file_only_once()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, Page);

        Assert.Matches("<button[^>]*type=\"submit\"[^>]*onclick=\"[^\"]*dataset\\.sent", page);
    }

    // Far over the limit the server would cut the request before the page could say anything.
    [Fact]
    public async Task A_request_far_over_the_limit_is_turned_back_before_it_is_read()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await UploadAsync(client, new byte[2 * 1024 * 1024]);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/employees/import?error=too-large", response.Headers.Location!.OriginalString);
        Assert.Contains("The file is larger than 1 MB.", page);
        Assert.Null(web.State.LastImport);
    }

    [Theory]
    [InlineData("en", "The file is larger than 1 MB.")]
    [InlineData("es", "El archivo pesa más de 1 MB.")]
    public async Task A_file_over_the_limit_is_refused_here_without_calling_the_api(string language, string message)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, language);

        var page = await TextOf(await UploadAsync(client, new byte[(1024 * 1024) + 1]));

        Assert.Contains(message, page);
        Assert.Null(web.State.LastImport);
    }

    [Theory]
    [InlineData("en", "Choose a CSV file first.")]
    [InlineData("es", "Elige primero un archivo CSV.")]
    public async Task Sending_no_file_asks_for_one(string language, string message)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, language);

        var page = await TextOf(await UploadAsync(client, file: null));

        Assert.Contains(message, page);
        Assert.Null(web.State.LastImport);
    }

    // The API may have imported the file and only the answer was lost, so the screen must not claim otherwise.
    [Fact]
    public async Task Without_an_answer_the_screen_asks_to_check_the_list_before_trying_again()
    {
        await using var web = new WebHarness();
        web.State.ImportAnswer = HttpStatusCode.InternalServerError;
        var client = await web.SignedInAsync(Hr);

        var page = await TextOf(await UploadAsync(client, Csv));

        Assert.Contains("The service did not answer. Check the list of employees before uploading the file again.", page);
        Assert.DoesNotContain("Nothing was imported.", page);
        Assert.DoesNotContain("Imported employees", page);
    }

    [Fact]
    public async Task A_post_without_the_antiforgery_token_is_refused_and_imports_nothing()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await UploadAsync(client, Csv, withToken: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(web.State.LastImport);
    }

    [Theory]
    [InlineData(Employee)]
    [InlineData(Manager)]
    [InlineData(Admin)]
    [InlineData(Platform)]
    public async Task Only_hr_opens_the_screen_uploads_or_gets_the_template(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);

        var open = await client.GetAsync(Page);
        var upload = await UploadAsync(client, Csv, pagePath: "/account");
        var template = await client.GetAsync($"{Page}/template");
        var home = await WebHarness.GetAsync(client, "/account");

        Assert.All(new[] { open, upload, template }, answer => Assert.Equal("/not-found", answer.Headers.Location?.OriginalString));
        Assert.Null(web.State.LastImport);
        Assert.DoesNotContain($"href=\"{Page}\"", home);
    }

    [Fact]
    public async Task The_menu_of_hr_has_the_link()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/account");

        Assert.Contains($"href=\"{Page}\"", page);
    }

    [Fact]
    public async Task The_template_is_downloaded_with_the_session_of_hr()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await client.GetAsync($"{Page}/template");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("employees-template.csv", response.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal(web.State.ImportTemplate, await response.Content.ReadAsByteArrayAsync());
    }

    [Theory]
    [InlineData("en", "The service is unavailable. Try again later.")]
    [InlineData("es", "El servicio no está disponible. Inténtalo más tarde.")]
    public async Task A_template_that_cannot_be_fetched_says_the_service_is_unavailable(string language, string message)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, language);
        web.State.Unreachable = true;

        var response = await client.GetAsync($"{Page}/template");
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/employees/import?error=unavailable", response.Headers.Location!.OriginalString);
        Assert.Contains(message, page);
    }

    [Fact]
    public async Task A_rejected_session_ends_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        web.State.RejectedSessions.Add(Hr);

        var response = await client.GetAsync($"{Page}/template");

        Assert.Equal("/session-ended", response.Headers.Location?.OriginalString);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
