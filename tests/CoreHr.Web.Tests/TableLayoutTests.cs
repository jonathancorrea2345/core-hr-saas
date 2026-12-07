using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

// The look itself is checked in a browser; these pin the markup the styles hang on.
public class TableLayoutTests
{
    [Fact]
    public async Task The_users_table_scrolls_inside_its_card_and_groups_the_actions_of_each_row()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("admin@andina.example");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Matches(new Regex(@"<div class=""table-scroll"">\s*<table class=""data-table"">"), page);
        // The three accounts are active or pending, so each one offers actions.
        Assert.Equal(3, Regex.Matches(page, "<div class=\"row-actions\">").Count);
        Assert.Matches(new Regex(@"<div class=""row-actions"">\s*<form[^>]*action=""/users/[^""]+/role"""), page);
    }

    [Fact]
    public async Task A_deactivated_account_offers_no_actions()
    {
        await using var web = new WebHarness();
        web.State.Users.Add(new FakeApiState.FakeUser("gone@andina.example", "Employee", "Deactivated"));
        var client = await web.SignedInAsync("admin@andina.example");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Equal(3, Regex.Matches(page, "<div class=\"row-actions\">").Count);
    }

    [Fact]
    public async Task The_companies_table_scrolls_inside_its_card_and_groups_the_action_of_each_row()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("platform@corehr.example");

        var page = await WebHarness.GetAsync(client, "/companies");

        Assert.Matches(new Regex(@"<div class=""table-scroll"">\s*<table class=""data-table"">"), page);
        Assert.Equal(web.State.Companies.Count, Regex.Matches(page, "<div class=\"row-actions\">").Count);
    }
}
