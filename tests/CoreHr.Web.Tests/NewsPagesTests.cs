using System.Net;
using CoreHr.Contracts.News;

namespace CoreHr.Web.Tests;

/// <summary>Every account of the company reads the news: the list, each piece of news with its image, and the links of its text.</summary>
public class NewsPagesTests
{
    private const string Admin = "admin@andina.example";
    private const string Platform = "platform@corehr.example";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static NewsResponse News(string title, string body = "Text", int daysAgo = 0) =>
        new(Guid.NewGuid(), title, body, new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.Zero).AddDays(-daysAgo), DateTimeOffset.UtcNow, 1, false);

    // The page as the browser receives it, without decoding the entities that keep text from being markup.
    private static async Task<string> RawAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadAsStringAsync();
    }

    private static string? PathOf(HttpResponseMessage response) =>
        response.Headers.Location is { IsAbsoluteUri: true } absolute ? absolute.AbsolutePath : response.Headers.Location?.OriginalString;

    // ---- The list

    [Theory]
    [InlineData("admin@andina.example", "en", "News")]
    [InlineData("hr@andina.example", "es", "Noticias")]
    [InlineData("manager@andina.example", "en", "News")]
    [InlineData("employee@andina.example", "es", "Noticias")]
    public async Task Every_account_of_the_company_has_the_news_in_the_menu_and_reads_the_list(string email, string language, string title)
    {
        await using var web = new WebHarness();
        var older = News("Office closed Friday", "The office is closed.", daysAgo: 3);
        var newer = News("New cafeteria", "Opens on Monday.");
        web.State.News.AddRange([newer, older]);
        var client = await web.SignedInAsync(email, language);

        var home = await WebHarness.GetAsync(client, "/account");
        var page = await WebHarness.GetAsync(client, "/news");

        Assert.Contains("href=\"/news\"", home);
        Assert.Contains($"<h1", page);
        Assert.Contains(title, page);
        Assert.Contains("New cafeteria", page);
        Assert.Contains("Opens on Monday.", page);
        Assert.Contains("2026-12-11", page);
        Assert.Contains("2026-12-08", page);
        Assert.Contains($"href=\"/news/{newer.Id}\"", page);
        Assert.True(page.IndexOf("New cafeteria", StringComparison.Ordinal) < page.IndexOf("Office closed Friday", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_platform_admin_has_no_news_in_the_menu_and_no_page()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var menu = await WebHarness.GetAsync(client, "/account");
        var response = await client.GetAsync("/news");

        Assert.DoesNotContain("href=\"/news\"", menu);
        Assert.Equal("/not-found", response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("en", "There is no news yet.")]
    [InlineData("es", "Todavía no hay noticias.")]
    public async Task A_company_without_news_is_told_so(string language, string text)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin, language);

        var page = await WebHarness.GetAsync(client, "/news");

        Assert.Contains(text, page);
    }

    [Fact]
    public async Task The_news_of_many_come_in_pages_of_twenty()
    {
        await using var web = new WebHarness();
        for (var index = 24; index >= 0; index--)
        {
            web.State.News.Add(News($"Headline {index:00}"));
        }

        var client = await web.SignedInAsync("employee@andina.example");

        var first = await WebHarness.GetAsync(client, "/news");
        var second = await WebHarness.GetAsync(client, "/news?page=2");
        var odd = await WebHarness.GetAsync(client, "/news?page=many");

        Assert.Contains("Page 1 of 2", first);
        Assert.Contains("href=\"/news?page=2\"", first);
        Assert.Contains("Headline 24", first);
        Assert.Contains("Headline 04", second);
        Assert.DoesNotContain("Headline 24", second);
        Assert.Contains("href=\"/news?page=1\"", second);
        Assert.Contains("Headline 24", odd);
    }

    [Fact]
    public async Task The_list_shows_a_small_picture_only_for_the_news_that_has_one()
    {
        await using var web = new WebHarness();
        var plain = News("Plain");
        var pictured = News("Pictured");
        web.State.News.AddRange([pictured, plain]);
        web.State.NewsImages[pictured.Id] = ("image/png", Png, "\"v1\"");
        var client = await web.SignedInAsync(Admin);

        var page = await WebHarness.GetAsync(client, "/news");

        Assert.Contains($"src=\"/news/{pictured.Id}/image\"", page);
        Assert.DoesNotContain($"/news/{plain.Id}/image", page);
    }

    [Fact]
    public async Task An_excerpt_that_was_cut_ends_in_an_ellipsis_and_a_whole_text_does_not()
    {
        await using var web = new WebHarness();
        web.State.News.Add(News("Long", new string('a', 150) + new string('b', 100)));
        web.State.News.Add(News("Short", "All of it."));
        web.State.News.Add(News("Exact", new string('x', 200)));
        var client = await web.SignedInAsync(Admin);

        var page = await WebHarness.GetAsync(client, "/news");

        Assert.Contains(new string('b', 50) + "…", page);
        Assert.Contains("All of it.</p>", page);
        Assert.DoesNotContain("All of it.…", page);
        Assert.Contains(new string('x', 200) + "</p>", page);
    }

    [Fact]
    public async Task The_text_of_a_title_and_of_an_excerpt_is_never_markup()
    {
        await using var web = new WebHarness();
        web.State.News.Add(News("<script>alert('t')</script>", "<img src=x onerror=alert(1)>"));
        var client = await web.SignedInAsync(Admin);

        var raw = await RawAsync(client, "/news");

        Assert.DoesNotContain("<script>alert", raw);
        Assert.DoesNotContain("<img src=x", raw);
        Assert.Contains("&lt;script&gt;", raw);
    }

    // ---- One piece of news

    [Theory]
    [InlineData("en", "Back to the news")]
    [InlineData("es", "Volver a las noticias")]
    public async Task A_piece_of_news_shows_its_whole_text_and_date(string language, string back)
    {
        await using var web = new WebHarness();
        var news = News("Holiday", "First line\nSecond line", daysAgo: 2);
        web.State.News.Add(news);
        var client = await web.SignedInAsync("employee@andina.example", language);

        var page = await WebHarness.GetAsync(client, $"/news/{news.Id}");

        Assert.Contains("Holiday", page);
        Assert.Contains("First line\nSecond line", page);
        Assert.Contains("2026-12-09", page);
        Assert.Contains("class=\"news-body\"", page);
        Assert.Contains(back, page);
        Assert.Contains("href=\"/news\"", page);
        Assert.DoesNotContain("/image", page);
    }

    [Fact]
    public async Task A_piece_of_news_with_an_image_shows_it_from_the_route_of_the_web()
    {
        await using var web = new WebHarness();
        var news = News("Picture");
        web.State.News.Add(news);
        web.State.NewsImages[news.Id] = ("image/png", Png, "\"v1\"");
        var client = await web.SignedInAsync("hr@andina.example");

        var page = await WebHarness.GetAsync(client, $"/news/{news.Id}");

        Assert.Matches($"<img[^>]*src=\"/news/{news.Id}/image\"", page);
    }

    [Fact]
    public async Task News_that_does_not_exist_sends_to_not_found()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);

        var response = await client.GetAsync($"/news/{Guid.NewGuid()}");
        var platform = await (await web.SignedInAsync(Platform)).GetAsync($"/news/{Guid.NewGuid()}");

        // A redirect made by the page carries the whole address; the one of an endpoint only the path.
        Assert.Equal("/not-found", PathOf(response));
        Assert.Equal("/not-found", PathOf(platform));
    }

    // ---- Links

    [Fact]
    public async Task A_web_address_in_the_text_is_a_link_that_opens_safely_and_the_punctuation_stays_outside()
    {
        await using var web = new WebHarness();
        var news = News("Survey", "Answer the survey: https://forms.gle/abc123. Also http://intranet.example/a?b=1&c=2, thanks (see https://x.example/p).");
        web.State.News.Add(news);
        var client = await web.SignedInAsync("employee@andina.example");

        var raw = await RawAsync(client, $"/news/{news.Id}");

        Assert.Contains("<a href=\"https://forms.gle/abc123\" rel=\"noopener noreferrer nofollow\" target=\"_blank\">https://forms.gle/abc123</a>.", raw);
        Assert.Contains("href=\"http://intranet.example/a?b=1&amp;c=2\"", raw);
        Assert.Contains("</a>, thanks (see <a href=\"https://x.example/p\"", raw);
        Assert.Contains("https://x.example/p</a>).", raw);
    }

    [Fact]
    public async Task Text_with_markup_or_other_schemes_stays_text_and_never_becomes_a_link_or_a_tag()
    {
        await using var web = new WebHarness();
        var news = News(
            "<b>Bold</b>",
            "<script>alert(1)</script> javascript:alert(2) data:text/html,<p>x</p> ftp://files.example/a mailto:a@b.example "
            + "[click](javascript:alert(3)) <a href=\"javascript:alert(4)\">x</a> https:// https://\" onmouseover=\"alert(5)");
        web.State.News.Add(news);
        var client = await web.SignedInAsync(Admin);

        var raw = await RawAsync(client, $"/news/{news.Id}");

        Assert.DoesNotContain("<script>alert", raw);
        Assert.DoesNotContain("<b>Bold", raw);
        Assert.DoesNotContain("<p>x", raw);
        Assert.DoesNotContain("href=\"javascript", raw);
        Assert.DoesNotContain("href=\"data:", raw);
        Assert.DoesNotContain("href=\"ftp:", raw);
        Assert.DoesNotContain("href=\"mailto:", raw);
        Assert.DoesNotContain("onmouseover=\"alert", raw);
        Assert.Contains("javascript:alert(2)", raw);
        Assert.Contains("&lt;script&gt;", raw);
        Assert.DoesNotContain("target=\"_blank\"", raw);
    }

    [Fact]
    public async Task The_scheme_may_be_written_in_capitals_and_a_link_without_a_host_is_not_one()
    {
        await using var web = new WebHarness();
        var news = News("Mixed", "HTTPS://Example.com/Path and https:///nohost and http://");
        web.State.News.Add(news);
        var client = await web.SignedInAsync(Admin);

        var raw = await RawAsync(client, $"/news/{news.Id}");

        Assert.Contains("rel=\"noopener noreferrer nofollow\" target=\"_blank\">HTTPS://Example.com/Path</a>", raw);
        Assert.DoesNotContain("href=\"https:///", raw);
        Assert.DoesNotContain("href=\"http://\"", raw);
    }

    // ---- The image route of the web

    [Theory]
    [InlineData("admin@andina.example")]
    [InlineData("hr@andina.example")]
    [InlineData("manager@andina.example")]
    [InlineData("employee@andina.example")]
    public async Task Any_account_of_the_company_gets_the_image_with_the_headers_that_keep_it_a_picture(string email)
    {
        await using var web = new WebHarness();
        var id = Guid.NewGuid();
        web.State.News.Add(News("With image") with { Id = id });
        web.State.NewsImages[id] = ("image/png", Png, "\"v1\"");
        var client = await web.SignedInAsync(email);

        var response = await client.GetAsync($"/news/{id}/image");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("\"v1\"", response.Headers.ETag?.ToString());
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.True(response.Headers.CacheControl?.NoCache);
        Assert.Contains("default-src 'none'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
    }

    [Fact]
    public async Task An_image_that_did_not_change_is_not_sent_again()
    {
        await using var web = new WebHarness();
        var id = Guid.NewGuid();
        web.State.News.Add(News("With image") with { Id = id });
        web.State.NewsImages[id] = ("image/png", Png, "\"v1\"");
        var client = await web.SignedInAsync("employee@andina.example");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/news/{id}/image");
        request.Headers.IfNoneMatch.ParseAdd("\"v1\"");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotModified, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("\"v1\"", web.State.LastIfNoneMatch);
    }

    [Fact]
    public async Task News_without_an_image_has_none_to_get_and_whoever_may_not_read_gets_nothing()
    {
        await using var web = new WebHarness();
        var id = Guid.NewGuid();
        web.State.News.Add(News("Plain") with { Id = id });
        web.State.NewsImages[Guid.NewGuid()] = ("image/png", Png, "\"v1\"");
        var client = await web.SignedInAsync(Admin);
        var platform = await web.SignedInAsync(Platform);

        var none = await client.GetAsync($"/news/{id}/image");
        var forbidden = await platform.GetAsync($"/news/{id}/image");
        var anonymous = await web.CreateClient().GetAsync($"/news/{id}/image");

        Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        Assert.Equal("/not-found", forbidden.Headers.Location?.OriginalString);
        Assert.StartsWith("/login", anonymous.Headers.Location!.OriginalString);
    }
}
