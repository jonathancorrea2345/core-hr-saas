using System.Collections.Concurrent;
using CoreHr.Application.Mail;

namespace CoreHr.Api.IntegrationTests.Mail;

/// <summary>Keeps the mail instead of sending it, so a test can read what a person would have received.</summary>
public sealed class CapturingMailSender : IMailSender
{
    private readonly ConcurrentQueue<OutgoingMail> _sent = new();

    /// <summary>When set, sending fails with this exception, as an unreachable mail server would.</summary>
    public Exception? Failure { get; set; }

    public IReadOnlyList<OutgoingMail> Sent => [.. _sent];

    public Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        _sent.Enqueue(mail);

        return Task.CompletedTask;
    }
}
