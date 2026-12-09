using System.Net;
using System.Text.RegularExpressions;
using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Tests;

public partial class OwnPhotoPageTests
{
    private const string Employee = "employee@andina.example";
    private const string Hr = "hr@andina.example";
    private const string Manager = "manager@andina.example";
    private const string Platform = "platform@corehr.example";

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static EmployeeResponse Ana(bool hasPhoto = false) => new(
        Guid.NewGuid(), "Ana", "Gómez", Guid.NewGuid(), "DOC-77", "ana.gomez@andina.example", new DateOnly(2026, 3, 1), Guid.NewGuid(),
        Guid.NewGuid(), "300 111 2222", "ana.home@example.com", "Calle 1", 4, "boss@andina.example", "Dora Boss", new DateOnly(2026, 12, 7),
        HasPhoto: hasPhoto);

    // Loads a page first, because its forms carry the antiforgery token the endpoint requires.
    private static async Task<HttpResponseMessage> PostPhotoAsync(
        HttpClient client, string pagePath, string postPath, byte[]? file, bool withToken = true)
    {
        var page = await WebHarness.GetAsync(client, pagePath);
        var content = new MultipartFormDataContent();
        if (withToken)
        {
            content.Add(new StringContent(AntiforgeryToken().Match(page).Groups[1].Value), "__RequestVerificationToken");
        }

        if (file is not null)
        {
            content.Add(new ByteArrayContent(file), "photo", "ana.png");
        }

        return await client.PostAsync(postPath, content);
    }

    [Theory]
    [InlineData("en", "Photo", "Upload photo", "JPEG or PNG, up to 500 KB.")]
    [InlineData("es", "Foto", "Subir foto", "JPEG o PNG, de hasta 500 KB.")]
    public async Task Without_a_photo_the_profile_shows_the_initials_and_offers_to_upload_one(
        string language, string title, string upload, string hint)
    {
        await using var web = new WebHarness();
        web.State.Own = Ana();
        var client = await web.SignedInAsync(Employee, language);

        var page = await WebHarness.GetAsync(client, "/me");

        Assert.Contains(title, page);
        Assert.Contains(upload, page);
        Assert.Contains(hint, page);
        Assert.Matches("<span[^>]*class=\"avatar\"[^>]*>AG</span>", page);
        Assert.DoesNotContain("<img", page);
        Assert.Contains("action=\"/me/photo\"", page);
        Assert.Contains("enctype=\"multipart/form-data\"", page);
        Assert.Matches("<input[^>]*type=\"file\"[^>]*name=\"photo\"", page);
        Assert.Contains("image/jpeg,image/png", page);
        Assert.DoesNotContain("action=\"/me/photo/remove\"", page);
    }

    [Theory]
    [InlineData("en", "Remove photo")]
    [InlineData("es", "Quitar foto")]
    public async Task With_a_photo_the_profile_shows_it_and_offers_to_remove_it(string language, string remove)
    {
        await using var web = new WebHarness();
        var own = web.State.Own = Ana(hasPhoto: true);
        var client = await web.SignedInAsync(Employee, language);

        var page = await WebHarness.GetAsync(client, "/me");

        Assert.Matches($"<img[^>]*class=\"avatar\"[^>]*src=\"/photos/{own.Id}\"|<img[^>]*src=\"/photos/{own.Id}\"[^>]*class=\"avatar\"", page);
        Assert.DoesNotContain(">AG</span>", page);
        Assert.Contains("action=\"/me/photo/remove\"", page);
        Assert.Contains(remove, page);
    }

    [Theory]
    [InlineData("en", "Your photo was saved.")]
    [InlineData("es", "Se guardó tu foto.")]
    public async Task Uploading_sends_the_file_to_the_api_and_says_it_was_saved(string language, string saved)
    {
        await using var web = new WebHarness();
        web.State.Own = Ana();
        var client = await web.SignedInAsync(Employee, language);

        var response = await PostPhotoAsync(client, "/me", "/me/photo", Png);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal((HttpStatusCode.Redirect, "/me?photo=saved"), (response.StatusCode, response.Headers.Location!.OriginalString));
        Assert.Equal(Png, web.State.LastPhoto);
        Assert.Contains(saved, page);
        Assert.Contains("action=\"/me/photo/remove\"", page);
    }

    [Theory]
    [InlineData("en", HttpStatusCode.BadRequest, EmployeeProblem.PhotoNotAnImageTitle, "not-an-image", "The file must be a JPEG or PNG image.")]
    [InlineData("es", HttpStatusCode.BadRequest, EmployeeProblem.PhotoNotAnImageTitle, "not-an-image", "El archivo debe ser una imagen JPEG o PNG.")]
    [InlineData("en", HttpStatusCode.RequestEntityTooLarge, EmployeeProblem.PhotoTooLargeTitle, "too-large", "The photo is larger than 500 KB.")]
    [InlineData("es", HttpStatusCode.RequestEntityTooLarge, EmployeeProblem.PhotoTooLargeTitle, "too-large", "La foto pesa más de 500 KB.")]
    public async Task What_the_api_refuses_comes_back_as_a_clear_message(
        string language, HttpStatusCode answer, string problem, string code, string message)
    {
        await using var web = new WebHarness();
        web.State.Own = Ana();
        web.State.OwnPhotoAnswer = answer;
        web.State.OwnPhotoProblem = problem;
        var client = await web.SignedInAsync(Employee, language);

        var response = await PostPhotoAsync(client, "/me", "/me/photo", Png);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal($"/me?photo={code}", response.Headers.Location!.OriginalString);
        Assert.Contains(message, page);
        Assert.DoesNotContain("was saved", page);
    }

    [Fact]
    public async Task A_photo_over_the_limit_is_refused_here_without_calling_the_api()
    {
        await using var web = new WebHarness();
        web.State.Own = Ana();
        var client = await web.SignedInAsync(Employee);

        var response = await PostPhotoAsync(client, "/me", "/me/photo", new byte[(500 * 1024) + 1]);

        Assert.Equal("/me?photo=too-large", response.Headers.Location!.OriginalString);
        Assert.Null(web.State.LastPhoto);
    }

    [Theory]
    [InlineData("en", "Choose a photo first.")]
    [InlineData("es", "Elige primero una foto.")]
    public async Task Sending_no_file_asks_for_one(string language, string message)
    {
        await using var web = new WebHarness();
        web.State.Own = Ana();
        var client = await web.SignedInAsync(Employee, language);

        var response = await PostPhotoAsync(client, "/me", "/me/photo", file: null);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/me?photo=missing", response.Headers.Location!.OriginalString);
        Assert.Null(web.State.LastPhoto);
        Assert.Contains(message, page);
    }

    [Theory]
    [InlineData("en", "Your photo was removed.")]
    [InlineData("es", "Se quitó tu foto.")]
    public async Task Removing_asks_the_api_and_says_it_was_removed(string language, string removed)
    {
        await using var web = new WebHarness();
        web.State.Own = Ana(hasPhoto: true);
        var client = await web.SignedInAsync(Employee, language);

        var response = await WebHarness.PostFormAsync(client, "/me", "/me/photo/remove", new());
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal((HttpStatusCode.Redirect, "/me?photo=removed"), (response.StatusCode, response.Headers.Location!.OriginalString));
        Assert.Equal(1, web.State.PhotoRemovals);
        Assert.Contains(removed, page);
        Assert.Matches(">AG</span>", page);
    }

    [Fact]
    public async Task An_unreachable_api_is_told_apart_from_a_refusal()
    {
        await using var web = new WebHarness();
        web.State.Own = Ana();
        web.State.OwnPhotoAnswer = HttpStatusCode.InternalServerError;
        var client = await web.SignedInAsync(Employee);

        var response = await PostPhotoAsync(client, "/me", "/me/photo", Png);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/me?photo=unavailable", response.Headers.Location!.OriginalString);
        Assert.Contains("The service is unavailable. Try again later.", page);
    }

    [Fact]
    public async Task A_post_without_the_antiforgery_token_is_refused_and_changes_nothing()
    {
        await using var web = new WebHarness();
        web.State.Own = Ana(hasPhoto: true);
        var client = await web.SignedInAsync(Employee);

        var put = await PostPhotoAsync(client, "/me", "/me/photo", Png, withToken: false);
        var remove = await client.PostAsync("/me/photo/remove", new FormUrlEncodedContent(new Dictionary<string, string>()));

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (put.StatusCode, remove.StatusCode));
        Assert.Null(web.State.LastPhoto);
        Assert.Equal(0, web.State.PhotoRemovals);
    }

    [Theory]
    [InlineData(Hr)]
    [InlineData(Manager)]
    [InlineData(Platform)]
    public async Task Only_an_employee_puts_or_removes_a_photo(string email)
    {
        await using var web = new WebHarness();
        web.State.Own = Ana(hasPhoto: true);
        var client = await web.SignedInAsync(email);

        var put = await PostPhotoAsync(client, "/account", "/me/photo", Png);
        var remove = await WebHarness.PostFormAsync(client, "/account", "/me/photo/remove", new());

        Assert.All(new[] { put, remove }, answer => Assert.Equal("/not-found", answer.Headers.Location?.OriginalString));
        Assert.Null(web.State.LastPhoto);
        Assert.Equal(0, web.State.PhotoRemovals);
    }

    [Fact]
    public async Task Without_a_session_the_upload_asks_to_sign_in()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();
        var page = await WebHarness.GetAsync(client, "/login");
        var token = AntiforgeryToken().Match(page).Groups[1].Value;
        var content = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new ByteArrayContent(Png), "photo", "ana.png" },
        };

        var response = await client.PostAsync("/me/photo", content);

        Assert.StartsWith("/login", response.Headers.Location!.OriginalString);
        Assert.Null(web.State.LastPhoto);
    }

    [Theory]
    [InlineData(Employee)]
    [InlineData(Hr)]
    [InlineData(Manager)]
    public async Task Any_account_of_the_company_gets_the_picture_of_a_colleague_with_its_headers(string email)
    {
        await using var web = new WebHarness();
        var id = Guid.NewGuid();
        web.State.Photos[id] = ("image/png", Png, "\"v1\"");
        var client = await web.SignedInAsync(email);

        var response = await client.GetAsync($"/photos/{id}");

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
    public async Task A_picture_that_did_not_change_is_not_sent_again()
    {
        await using var web = new WebHarness();
        var id = Guid.NewGuid();
        web.State.Photos[id] = ("image/png", Png, "\"v1\"");
        var client = await web.SignedInAsync(Employee);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/photos/{id}");
        request.Headers.IfNoneMatch.ParseAdd("\"v1\"");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotModified, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("\"v1\"", web.State.LastIfNoneMatch);
    }

    [Fact]
    public async Task Someone_without_a_picture_has_none_to_get()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Employee);

        var response = await client.GetAsync($"/photos/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_platform_admin_and_whoever_has_no_session_get_no_pictures()
    {
        await using var web = new WebHarness();
        var id = Guid.NewGuid();
        web.State.Photos[id] = ("image/png", Png, "\"v1\"");
        var platform = await web.SignedInAsync(Platform);

        var admin = await platform.GetAsync($"/photos/{id}");
        var anonymous = await web.CreateClient().GetAsync($"/photos/{id}");

        Assert.Equal("/not-found", admin.Headers.Location?.OriginalString);
        Assert.StartsWith("/login", anonymous.Headers.Location!.OriginalString);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
