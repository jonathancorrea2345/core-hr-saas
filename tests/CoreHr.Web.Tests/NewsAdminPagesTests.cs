using System.Net;
using System.Text.RegularExpressions;
using CoreHr.Contracts.News;

namespace CoreHr.Web.Tests;

/// <summary>The Company Admin publishes, edits and deletes the news of the company; no other account is even offered it.</summary>
public partial class NewsAdminPagesTests
{
    private const string Admin = "admin@andina.example";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static NewsResponse News(string title = "Office closed", string body = "Closed on Friday.", int version = 3) =>
        new(Guid.NewGuid(), title, body, new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.Zero), DateTimeOffset.UtcNow, version, false);

    // Sends the form of a page as the browser does: its hidden fields (antiforgery token, form name, version) plus what is typed.
    private static async Task<HttpResponseMessage> SubmitAsync(
        HttpClient client, string path, Dictionary<string, string> typed, byte[]? image = null, string postPath = "")
    {
        var page = await WebHarness.GetAsync(client, path);
        var content = new MultipartFormDataContent();
        var fields = new Dictionary<string, string>();
        foreach (Match input in HiddenInput().Matches(page))
        {
            var name = Attribute(input.Value, "name");
            if (name is not null)
            {
                fields[name] = Attribute(input.Value, "value") ?? "";
            }
        }

        foreach (var (name, value) in typed)
        {
            fields[name] = value;
        }

        foreach (var (name, value) in fields)
        {
            content.Add(new StringContent(value), name);
        }

        if (image is not null)
        {
            var file = new ByteArrayContent(image);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            content.Add(file, "image", "picture.png");
        }

        return await client.PostAsync(postPath.Length == 0 ? path : postPath, content);
    }

    private static string? Attribute(string tag, string name) =>
        Regex.Match(tag, $"\\b{name}=\"([^\"]*)\"") is { Success: true } found ? System.Net.WebUtility.HtmlDecode(found.Groups[1].Value) : null;

    [GeneratedRegex("<input[^>]*type=\"hidden\"[^>]*>")]
    private static partial Regex HiddenInput();

    private static string Where(HttpResponseMessage response) =>
        response.Headers.Location is { IsAbsoluteUri: true } absolute ? absolute.PathAndQuery : response.Headers.Location?.OriginalString ?? "";

    // ---- Who is offered what

    [Theory]
    [InlineData("admin@andina.example", true)]
    [InlineData("hr@andina.example", false)]
    [InlineData("manager@andina.example", false)]
    [InlineData("employee@andina.example", false)]
    public async Task Only_the_company_admin_is_offered_to_publish_edit_and_delete(string email, bool offered)
    {
        await using var web = new WebHarness();
        var news = News();
        web.State.News.Add(news);
        var client = await web.SignedInAsync(email, "en");

        var list = await WebHarness.GetAsync(client, "/news");
        var read = await WebHarness.GetAsync(client, $"/news/{news.Id}");

        Assert.Equal(offered, list.Contains("href=\"/news/new\"", StringComparison.Ordinal));
        Assert.Equal(offered, read.Contains($"href=\"/news/{news.Id}/edit\"", StringComparison.Ordinal));
        Assert.Equal(offered, read.Contains($"href=\"/news/{news.Id}/delete\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("hr@andina.example")]
    [InlineData("manager@andina.example")]
    [InlineData("employee@andina.example")]
    [InlineData("platform@corehr.example")]
    public async Task The_other_roles_cannot_open_the_screens_to_publish_edit_or_delete(string email)
    {
        await using var web = new WebHarness();
        var news = News();
        web.State.News.Add(news);
        var client = await web.SignedInAsync(email, "en");

        foreach (var path in new[] { "/news/new", $"/news/{news.Id}/edit", $"/news/{news.Id}/delete" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal("/not-found", response.Headers.Location?.OriginalString);
        }
    }

    // ---- Publish

    [Fact]
    public async Task The_company_admin_publishes_a_piece_of_news_with_its_image()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin, "en");

        var response = await SubmitAsync(client, "/news/new", new() { ["title"] = "New cafeteria", ["body"] = "Opens on Monday." }, Png);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/news?created=true", Where(response));
        var write = Assert.Single(web.State.NewsWrites);
        Assert.Null(write.Id);
        Assert.Equal(new NewsRequest("New cafeteria", "Opens on Monday.", null), write.Request);
        var created = Assert.Single(web.State.News);
        var upload = Assert.Single(web.State.NewsImageUploads);
        Assert.Equal(created.Id, upload.Id);
        Assert.Equal(Png, upload.Data);
        var list = await WebHarness.GetAsync(client, Where(response));
        Assert.Contains("The news was published.", list);
        Assert.Contains("New cafeteria", list);
    }

    [Fact]
    public async Task Publishing_without_an_image_sends_no_image()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin, "en");

        var response = await SubmitAsync(client, "/news/new", new() { ["title"] = "New cafeteria", ["body"] = "Opens on Monday." });

        Assert.Equal("/news?created=true", Where(response));
        Assert.Empty(web.State.NewsImageUploads);
    }

    [Fact]
    public async Task A_rejected_news_is_explained_and_what_was_written_is_not_lost()
    {
        await using var web = new WebHarness();
        web.State.NextNewsRefusal = (HttpStatusCode.BadRequest, NewsProblem.InvalidTitle, [NewsProblem.Fields.Title]);
        var client = await web.SignedInAsync(Admin, "en");

        var response = await SubmitAsync(client, "/news/new", new() { ["title"] = "A title", ["body"] = "Line one\nLine two" }, Png);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Check these fields: Title.", page);
        Assert.Contains("value=\"A title\"", page);
        Assert.Contains("Line one\nLine two", page);
        Assert.Empty(web.State.News);
        Assert.Empty(web.State.NewsImageUploads);
    }

    [Fact]
    public async Task A_late_submission_of_an_edit_is_explained_and_the_text_is_kept()
    {
        await using var web = new WebHarness();
        var news = News("Old title", "Old text", version: 3);
        web.State.News.Add(news);
        web.State.NextNewsRefusal = (HttpStatusCode.Conflict, NewsProblem.StaleTitle, []);
        var client = await web.SignedInAsync(Admin, "en");

        var response = await SubmitAsync(client, $"/news/{news.Id}/edit", new() { ["title"] = "My title", ["body"] = "My text" });
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Someone else changed this news", page);
        Assert.Contains("value=\"My title\"", page);
        Assert.Contains("My text", page);
        Assert.Equal("Old title", web.State.News.Single().Title);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, NewsProblem.ImageNotAnImageTitle, "The image must be a JPEG or PNG file.")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, NewsProblem.ImageTooLargeTitle, "The image is larger than 1 MB.")]
    public async Task A_rejected_image_is_explained_and_the_written_text_stays(HttpStatusCode status, string title, string explanation)
    {
        await using var web = new WebHarness();
        web.State.NextNewsImageRefusal = (status, title);
        var client = await web.SignedInAsync(Admin, "en");

        var response = await SubmitAsync(client, "/news/new", new() { ["title"] = "With a bad image", ["body"] = "Text kept" }, Png);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var created = Assert.Single(web.State.News);
        Assert.StartsWith($"/news/{created.Id}/edit?", Where(response), StringComparison.Ordinal);
        var page = await WebHarness.GetAsync(client, Where(response));
        Assert.Contains(explanation, page);
        Assert.Contains("value=\"With a bad image\"", page);
        Assert.Contains("Text kept", page);
        Assert.Empty(web.State.NewsImageUploads);
    }

    // ---- Edit

    [Fact]
    public async Task Line_breaks_are_sent_as_one_character_so_the_limit_the_browser_applies_is_the_one_the_api_applies()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin, "en");

        await SubmitAsync(client, "/news/new", new() { ["title"] = "T", ["body"] = "one\r\ntwo\rthree" });

        Assert.Equal("one\ntwo\nthree", Assert.Single(web.State.NewsWrites).Request.Body);
    }

    [Fact]
    public async Task A_news_deleted_before_its_image_was_saved_sends_the_admin_to_the_list_with_the_explanation()
    {
        await using var web = new WebHarness();
        web.State.NextNewsImageRefusal = (HttpStatusCode.NotFound, NewsProblem.NotFoundTitle);
        var client = await web.SignedInAsync(Admin, "en");

        var response = await SubmitAsync(client, "/news/new", new() { ["title"] = "T", ["body"] = "B" }, Png);

        Assert.Equal("/news?error=not-found", Where(response));
    }

    [Fact]
    public async Task Editing_shows_what_is_saved_and_sends_the_version_that_was_read()
    {
        await using var web = new WebHarness();
        var news = News("Old title", "Old text", version: 3);
        web.State.News.Add(news);
        var client = await web.SignedInAsync(Admin, "es");

        var form = await WebHarness.GetAsync(client, $"/news/{news.Id}/edit");
        var response = await SubmitAsync(client, $"/news/{news.Id}/edit", new() { ["title"] = "New title", ["body"] = "New text" });

        Assert.Contains("value=\"Old title\"", form);
        Assert.Contains("Old text", form);
        Assert.Contains("Editar noticia", form);
        Assert.Equal("/news?saved=true", Where(response));
        var write = Assert.Single(web.State.NewsWrites);
        Assert.Equal(news.Id, write.Id);
        Assert.Equal(new NewsRequest("New title", "New text", 3), write.Request);
        Assert.Empty(web.State.NewsImageUploads);
    }

    [Fact]
    public async Task Choosing_an_image_while_editing_replaces_it_and_the_checkbox_removes_it()
    {
        await using var web = new WebHarness();
        var news = News();
        web.State.News.Add(news);
        web.State.NewsImages[news.Id] = ("image/png", Png, "\"old\"");
        var client = await web.SignedInAsync(Admin, "en");

        var form = await WebHarness.GetAsync(client, $"/news/{news.Id}/edit");
        await SubmitAsync(client, $"/news/{news.Id}/edit", new() { ["title"] = "T", ["body"] = "B" }, [0x89, 0x50, 0x4E, 0x47, 9]);
        var removal = await SubmitAsync(client, $"/news/{news.Id}/edit", new() { ["title"] = "T", ["body"] = "B", ["removeImage"] = "true" });

        Assert.Contains("name=\"removeImage\"", form);
        Assert.Equal(news.Id, Assert.Single(web.State.NewsImageUploads).Id);
        Assert.Equal(news.Id, Assert.Single(web.State.NewsImageRemovals));
        Assert.Equal("/news?saved=true", Where(removal));
    }

    [Fact]
    public async Task Editing_a_piece_of_news_that_is_gone_says_so()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin, "en");

        var page = await WebHarness.GetAsync(client, $"/news/{Guid.NewGuid()}/edit");

        Assert.Contains("That news no longer exists.", page);
    }

    // ---- Delete

    [Theory]
    [InlineData("en", "This cannot be undone.")]
    [InlineData("es", "No se puede deshacer.")]
    public async Task Deleting_asks_for_confirmation_and_then_deletes_the_news_with_its_image(string language, string warning)
    {
        await using var web = new WebHarness();
        var news = News("Office closed");
        web.State.News.Add(news);
        web.State.NewsImages[news.Id] = ("image/png", Png, "\"v\"");
        var client = await web.SignedInAsync(Admin, language);

        var confirmation = await WebHarness.GetAsync(client, $"/news/{news.Id}/delete");
        Assert.Contains("Office closed", confirmation);
        Assert.Contains(warning, confirmation);
        Assert.Contains($"action=\"/news/{news.Id}/delete\"", confirmation);
        Assert.Empty(web.State.NewsDeletions);

        var response = await WebHarness.PostFormAsync(client, $"/news/{news.Id}/delete", $"/news/{news.Id}/delete", new());

        Assert.Equal("/news?deleted=true", Where(response));
        Assert.Equal(news.Id, Assert.Single(web.State.NewsDeletions));
        Assert.DoesNotContain("Office closed", await WebHarness.GetAsync(client, "/news"));
    }

    [Fact]
    public async Task Deleting_what_someone_else_already_deleted_is_explained_instead_of_failing()
    {
        await using var web = new WebHarness();
        var news = News();
        web.State.News.Add(news);
        var client = await web.SignedInAsync(Admin, "en");
        var confirmation = await WebHarness.GetAsync(client, $"/news/{news.Id}/delete");
        var token = Regex.Match(confirmation, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        web.State.News.Clear();

        var response = await client.PostAsync(
            $"/news/{news.Id}/delete", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
        var list = await WebHarness.GetAsync(client, Where(response));

        Assert.Equal("/news?error=not-found", Where(response));
        Assert.Contains("That news no longer exists.", list);
    }
}
