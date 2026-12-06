using CoreHr.Api.IntegrationTests.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CoreHr.Api.IntegrationTests.Mail;

public sealed class MailConfigurationTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    [Theory]
    [InlineData("Mail:Host")]
    [InlineData("Mail:From")]
    public void Without_the_mail_server_settings_the_api_does_not_start_and_names_them(string missing)
    {
        // Production has no mail settings in its files, so the environment must bring both.
        using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production")
                .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
                .UseSetting("Web:BaseUrl", "https://web.example");
            foreach (var setting in new[] { "Mail:Host", "Mail:From" }.Where(setting => setting != missing))
            {
                builder.UseSetting(setting, "set.example");
            }
        });

        var failure = Assert.Throws<InvalidOperationException>(() => api.CreateClient());

        Assert.Contains("Mail:Host", failure.Message);
        Assert.Contains("Mail:From", failure.Message);
    }
}
