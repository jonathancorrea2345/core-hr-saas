using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

/// <summary>Reads the mail that Compose delivers to Mailpit.</summary>
public static class Mailbox
{
    private static readonly HttpClient Client = new()
    {
        BaseAddress = new Uri(Environment.GetEnvironmentVariable("E2E_MAIL_URL") ?? "http://127.0.0.1:8025")
    };

    /// <summary>Returns the path and query of the first link to <paramref name="path"/> mailed to the address.</summary>
    public static async Task<string> LinkSentToAsync(string address, string path)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);

        while (DateTime.UtcNow < deadline)
        {
            var found = await Client.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={Uri.EscapeDataString($"to:{address}")}");

            foreach (var summary in found.GetProperty("messages").EnumerateArray())
            {
                var message = await Client.GetFromJsonAsync<JsonElement>($"/api/v1/message/{summary.GetProperty("ID").GetString()}");
                var link = Regex.Match(message.GetProperty("Text").GetString()!, $@"https?://\S+{Regex.Escape(path)}\?\S+");

                if (link.Success)
                {
                    return new Uri(link.Value).PathAndQuery;
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        throw new TimeoutException($"No mail with a link to {path} reached {address}.");
    }
}
