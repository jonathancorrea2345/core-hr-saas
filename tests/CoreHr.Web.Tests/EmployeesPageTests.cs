using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

public class EmployeesPageTests
{
    private const string Hr = "hr@andina.example";

    private static void Hire(WebHarness web, int count)
    {
        web.State.Employees.Clear();
        for (var number = 1; number <= count; number++)
        {
            web.State.Employees.Add(new(
                "Name", $"Last{number:00}", $"e{number:00}@andina.example", web.State.Positions[0].Id, web.State.Departments[0].Id));
        }
    }

    [Theory]
    [InlineData("en", "Total: 2", "Work email")]
    [InlineData("es", "Total: 2", "Correo laboral")]
    public async Task HR_sees_each_employee_with_email_position_and_department(string language, string total, string heading)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, "/employees");

        Assert.Matches(new Regex(@"<div class=""table-scroll"">\s*<table class=""data-table employee-list"" role=""table"">"), page);
        Assert.Matches(
            new Regex("Gómez, Ana.*?ana@andina.example.*?Accountant.*?Finance.*?Pérez, Luis.*?Seller.*?Sales", RegexOptions.Singleline),
            page);
        Assert.Contains(total, page);
        Assert.Contains(heading, page);
        // One page needs no way to move between pages.
        Assert.DoesNotContain("class=\"pager\"", page);
    }

    [Fact]
    public async Task The_menu_offers_employees_to_HR_only()
    {
        await using var web = new WebHarness();

        var hr = await WebHarness.GetAsync(await web.SignedInAsync(Hr), "/account");
        var admin = await WebHarness.GetAsync(await web.SignedInAsync("admin@andina.example"), "/account");

        Assert.Contains("href=\"/employees\"", hr);
        Assert.DoesNotContain("href=\"/employees\"", admin);
    }

    [Theory]
    [InlineData("admin@andina.example")]
    [InlineData("platform@corehr.example")]
    public async Task Other_roles_cannot_open_the_page_and_the_api_is_not_called(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var calls = web.State.Calls.Count;

        var page = await client.GetAsync("/employees");

        Assert.Equal("/not-found", page.Headers.Location!.OriginalString);
        Assert.Equal(calls, web.State.Calls.Count);
    }

    // ---- Filters

    [Fact]
    public async Task The_filters_are_sent_to_the_api_and_stay_in_the_form()
    {
        await using var web = new WebHarness();
        var department = web.State.Departments[0].Id;
        var position = web.State.Positions[0].Id;
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(
            client, $"/employees?name={Uri.EscapeDataString("Gó & co")}&departmentId={department}&positionId={position}");

        Assert.Equal(
            $"?name={Uri.EscapeDataString("Gó & co")}&departmentId={department}&positionId={position}&page=1",
            web.State.LastEmployeeQuery);
        Assert.Contains("value=\"Gó & co\"", page);
        Assert.Matches(new Regex($"<option value=\"{department}\" selected"), page);
        Assert.Matches(new Regex($"<option value=\"{position}\" selected"), page);
        Assert.Contains("No employee matches the filters.", page);
        Assert.Contains("href=\"/employees\"", page);
    }

    [Fact]
    public async Task The_filter_form_searches_by_address_and_offers_every_department_and_position()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/employees");

        Assert.Matches(new Regex("<form method=\"get\" action=\"/employees\""), page);
        foreach (var id in web.State.Departments.Select(d => d.Id).Concat(web.State.Positions.Select(p => p.Id)))
        {
            Assert.Contains($"<option value=\"{id}\"", page);
        }
    }

    [Fact]
    public async Task Values_that_are_not_filters_are_ignored()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/employees?departmentId=abc&positionId=&page=-3&name=%20");

        Assert.Equal("?page=1", web.State.LastEmployeeQuery);
        Assert.Contains("Total: 2", page);
    }

    // ---- Status

    private static void Leave(WebHarness web) =>
        web.State.Employees.Add(new("Rosa", "Zapata", "rosa@andina.example", web.State.Positions[0].Id, web.State.Departments[0].Id)
        {
            TerminatedOn = new DateOnly(2026, 10, 1),
        });

    [Theory]
    [InlineData("en", "Status", "Active", "Terminated", "Terminated on")]
    [InlineData("es", "Estado", "Activos", "De baja", "Fecha de baja")]
    public async Task The_status_filter_offers_active_and_terminated_and_starts_on_active(
        string language, string label, string active, string terminated, string heading)
    {
        await using var web = new WebHarness();
        Leave(web);
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, "/employees");

        Assert.Contains($"<label for=\"status\">{label}</label>", page);
        Assert.Matches(new Regex($"<option value=\"active\" selected[^>]*>{active}</option>"), page);
        Assert.Matches(new Regex($"<option value=\"terminated\"[^>]*>{terminated}</option>"), page);
        Assert.DoesNotContain("Zapata", page);
        Assert.DoesNotContain(heading, page);
        Assert.Equal("?page=1", web.State.LastEmployeeQuery);
    }

    [Fact]
    public async Task Terminated_employees_are_listed_without_position_or_department_and_with_the_day_they_left()
    {
        await using var web = new WebHarness();
        Leave(web);
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/employees?name=Rosa&status=terminated");

        Assert.Equal("?name=Rosa&status=terminated&page=1", web.State.LastEmployeeQuery);
        Assert.Matches(new Regex("<option value=\"terminated\" selected"), page);
        Assert.Matches(new Regex("Zapata, Rosa.*?rosa@andina.example.*?—.*?—.*?2026-10-01", RegexOptions.Singleline), page);
        Assert.Contains("Terminated on", page);
        Assert.Contains("Total: 1", page);
        Assert.Contains("class=\"clear-filters\"", page);
        Assert.DoesNotContain("Gómez", page);
    }

    [Fact]
    public async Task The_terminated_filter_alone_counts_as_a_filter_and_keeps_its_pages()
    {
        await using var web = new WebHarness();
        Leave(web);
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/employees?status=terminated");

        Assert.Contains("class=\"clear-filters\"", page);
        Assert.Contains("Zapata, Rosa", page);
    }

    [Fact]
    public async Task A_status_that_is_not_known_is_ignored()
    {
        await using var web = new WebHarness();
        Leave(web);
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/employees?status=everyone");

        Assert.Equal("?page=1", web.State.LastEmployeeQuery);
        Assert.Contains("Total: 2", page);
        Assert.DoesNotContain("Zapata", page);
    }

    // ---- Pages

    [Fact]
    public async Task Pages_are_linked_keeping_the_filters()
    {
        await using var web = new WebHarness();
        Hire(web, 45);
        var client = await web.SignedInAsync(Hr);

        var first = await WebHarness.GetAsync(client, "/employees?name=Name");
        var second = await WebHarness.GetAsync(client, "/employees?name=Name&page=2");
        var last = await WebHarness.GetAsync(client, "/employees?name=Name&page=3");

        Assert.Contains("Page 1 of 3", first);
        Assert.DoesNotContain("Previous", first);
        Assert.Contains("href=\"/employees?name=Name&page=2\"", first);
        Assert.Contains("Page 2 of 3", second);
        Assert.Contains("href=\"/employees?name=Name&page=1\"", second);
        Assert.Contains("href=\"/employees?name=Name&page=3\"", second);
        Assert.Contains("Last45", last);
        Assert.DoesNotContain("Next", last);
    }

    [Fact]
    public async Task A_page_past_the_end_leads_back_to_the_last_one()
    {
        await using var web = new WebHarness();
        Hire(web, 25);
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/employees?page=9");

        Assert.Contains("href=\"/employees?page=2\"", page);
        Assert.DoesNotContain("Next", page);
    }

    // ---- Nothing to show

    [Fact]
    public async Task A_company_without_employees_says_so()
    {
        await using var web = new WebHarness();
        web.State.Employees.Clear();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/employees");

        Assert.Contains("There are no employees yet.", page);
        Assert.DoesNotContain("<table", page);
    }
}
