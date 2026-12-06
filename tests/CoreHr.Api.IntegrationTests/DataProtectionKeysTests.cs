using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

public class DataProtectionKeysTests
{
    // The host starts without reaching the database, as the health tests show.
    private const string AnyConnection =
        "Host=127.0.0.1;Port=1;Database=corehr;Username=corehr_app;Password=unused;Timeout=2";

    [Fact]
    public void The_keys_that_protect_the_tokens_are_stored_where_configured()
    {
        var keys = Directory.CreateTempSubdirectory("corehr-api-keys-");
        try
        {
            using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
                .UseSetting("ConnectionStrings:CoreHr", AnyConnection)
                .UseSetting("DataProtection:KeysPath", keys.FullName));

            api.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("value");

            Assert.NotEmpty(keys.GetFiles("key-*.xml"));
        }
        finally
        {
            keys.Delete(recursive: true);
        }
    }
}
