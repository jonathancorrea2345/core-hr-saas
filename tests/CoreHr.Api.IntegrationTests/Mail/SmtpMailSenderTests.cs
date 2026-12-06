using System.Net.Http.Json;
using System.Text.Json;
using CoreHr.Application.Mail;
using CoreHr.Infrastructure.Mail;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Options;

namespace CoreHr.Api.IntegrationTests.Mail;

/// <summary>The real SMTP delivery, against a Mailpit server that keeps what it receives.</summary>
public sealed class SmtpMailSenderTests : IAsyncLifetime
{
    private const ushort SmtpPort = 1025;
    private const ushort ApiPort = 8025;

    private readonly IContainer _mailpit = new ContainerBuilder("axllent/mailpit:v1")
        .WithPortBinding(SmtpPort, true)
        .WithPortBinding(ApiPort, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(ApiPort).ForPath("/api/v1/info")))
        .Build();

    public Task InitializeAsync() => _mailpit.StartAsync();

    public Task DisposeAsync() => _mailpit.DisposeAsync().AsTask();

    [Fact]
    public async Task A_message_reaches_the_server_with_sender_recipient_subject_and_body()
    {
        var sender = CreateSender();

        await sender.SendAsync(
            new OutgoingMail("ana@example.com", "Recuperar contraseña", "Hola Ana,\nusa este enlace: https://web.example/reset?x=1"),
            CancellationToken.None);

        var message = await ReadOnlyMessageAsync();
        Assert.Equal("no-reply@corehr.example", message.GetProperty("From").GetProperty("Address").GetString());
        Assert.Equal("ana@example.com", message.GetProperty("To")[0].GetProperty("Address").GetString());
        Assert.Equal("Recuperar contraseña", message.GetProperty("Subject").GetString());
        Assert.Contains("usa este enlace: https://web.example/reset?x=1", message.GetProperty("Text").GetString());
    }

    [Fact]
    public async Task A_server_that_cannot_be_reached_makes_the_sending_fail()
    {
        var sender = new SmtpMailSender(Options.Create(new MailOptions { Host = "127.0.0.1", Port = 1, From = "no-reply@corehr.example" }));

        await Assert.ThrowsAnyAsync<Exception>(() =>
            sender.SendAsync(new OutgoingMail("ana@example.com", "Subject", "Body"), CancellationToken.None));
    }

    private SmtpMailSender CreateSender() =>
        new(Options.Create(new MailOptions
        {
            Host = _mailpit.Hostname,
            Port = _mailpit.GetMappedPublicPort(SmtpPort),
            From = "no-reply@corehr.example",
        }));

    private async Task<JsonElement> ReadOnlyMessageAsync()
    {
        using var http = new HttpClient { BaseAddress = new Uri($"http://{_mailpit.Hostname}:{_mailpit.GetMappedPublicPort(ApiPort)}") };
        var list = await http.GetFromJsonAsync<JsonElement>("/api/v1/messages");
        Assert.Equal(1, list.GetProperty("total").GetInt32());

        return await http.GetFromJsonAsync<JsonElement>($"/api/v1/message/{list.GetProperty("messages")[0].GetProperty("ID").GetString()}");
    }
}
