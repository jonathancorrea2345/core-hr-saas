namespace CoreHr.Infrastructure.Accounts;

/// <summary>The text of the mail, one version per language. It is plain text, so nothing needs escaping.</summary>
internal static class PasswordRecoveryMessages
{
    private const string DefaultLanguage = "es";

    private static readonly Dictionary<string, (string Subject, string Body)> Texts = new()
    {
        ["es"] = (
            "Recupera tu contraseña de Core HR",
            "Hola,\n\nRecibimos una solicitud para restablecer la contraseña de tu cuenta de Core HR. "
            + "Abre este enlace para definir una contraseña nueva. Sirve una sola vez y vence en 1 hora:\n\n{0}\n\n"
            + "Si no lo pediste, ignora este mensaje: tu contraseña no cambia."),
        ["en"] = (
            "Reset your Core HR password",
            "Hello,\n\nWe received a request to reset the password of your Core HR account. "
            + "Open this link to choose a new password. It works once and expires in 1 hour:\n\n{0}\n\n"
            + "If you did not ask for it, ignore this message: your password does not change."),
    };

    public static (string Subject, string Body) For(string language, string link)
    {
        var (subject, body) = Texts.TryGetValue(language, out var found) ? found : Texts[DefaultLanguage];

        return (subject, string.Format(System.Globalization.CultureInfo.InvariantCulture, body, link));
    }
}
