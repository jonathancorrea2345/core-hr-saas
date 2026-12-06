namespace CoreHr.Application.Mail;

/// <summary>A plain text message for one recipient.</summary>
public sealed record OutgoingMail(string To, string Subject, string Body);

/// <summary>Sends the mail the system writes: password recovery now, invitations later.</summary>
public interface IMailSender
{
    Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken);
}
