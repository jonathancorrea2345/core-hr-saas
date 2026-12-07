namespace CoreHr.Web.Tests;

/// <summary>Deleting what an employee uses is refused, and the page says why.</summary>
public class InUseDeletionTests
{
    [Theory]
    [InlineData("hr@andina.example", "/departments", "en", "A department with employees cannot be deleted.")]
    [InlineData("hr@andina.example", "/departments", "es", "Un departamento con empleados no se puede eliminar.")]
    [InlineData("hr@andina.example", "/positions", "en", "A position held by employees cannot be deleted.")]
    [InlineData("hr@andina.example", "/positions", "es", "Un cargo con empleados no se puede eliminar.")]
    [InlineData("admin@andina.example", "/company/document-types", "en", "A document type used by employees cannot be deleted.")]
    [InlineData("admin@andina.example", "/company/document-types", "es", "Un tipo de documento en uso no se puede eliminar.")]
    public async Task The_refusal_is_explained(string email, string page, string language, string reason)
    {
        await using var web = new WebHarness();
        var id = page switch
        {
            "/departments" => web.State.Departments.First(d => web.State.Departments.All(child => child.ParentId != d.Id)).Id,
            "/positions" => web.State.Positions[0].Id,
            _ => web.State.DocumentTypes[0].Id,
        };
        web.State.InUse.Add(id);
        var client = await web.SignedInAsync(email, language);
        var path = $"{page}/{id}/delete";

        var response = await WebHarness.PostFormAsync(client, path, path, []);
        var result = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal($"{page}?error=in-use", response.Headers.Location.OriginalString);
        Assert.Contains(reason, System.Net.WebUtility.HtmlDecode(result));
    }
}
