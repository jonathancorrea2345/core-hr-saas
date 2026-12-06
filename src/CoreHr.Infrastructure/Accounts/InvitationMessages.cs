namespace CoreHr.Infrastructure.Accounts;

/// <summary>The text of the invitation mail, one version per language. It is plain text, so nothing needs escaping.</summary>
internal static class InvitationMessages
{
    private const string DefaultLanguage = "es";

    private static readonly Dictionary<string, (string Subject, string Body)> Texts = new()
    {
        ["es"] = (
            "Te invitaron a Core HR",
            "Hola,\n\nTe invitaron a unirte a {0} en Core HR. "
            + "Abre este enlace para definir tu contraseña y activar tu cuenta. Sirve una sola vez y vence en 7 días:\n\n{1}\n\n"
            + "Si no esperabas esta invitación, ignora este mensaje."),
        ["en"] = (
            "You have been invited to Core HR",
            "Hello,\n\nYou have been invited to join {0} on Core HR. "
            + "Open this link to choose your password and activate your account. It works once and expires in 7 days:\n\n{1}\n\n"
            + "If you were not expecting this invitation, ignore this message."),
    };

    public static (string Subject, string Body) For(string language, string companyName, string link)
    {
        var (subject, body) = Texts.TryGetValue(language, out var found) ? found : Texts[DefaultLanguage];

        return (subject, string.Format(System.Globalization.CultureInfo.InvariantCulture, body, companyName, link));
    }
}
