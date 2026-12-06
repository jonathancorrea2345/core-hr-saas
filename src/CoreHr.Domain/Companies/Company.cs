namespace CoreHr.Domain.Companies;

public sealed class Company
{
    private static readonly string[] SupportedLanguages = ["es", "en"];

    private Company(
        Guid id,
        string identifier,
        string name,
        string timeZone,
        string defaultLanguage,
        CompanyStatus status,
        DateTimeOffset createdAt)
    {
        Id = id;
        Identifier = identifier;
        Name = name;
        TimeZone = timeZone;
        DefaultLanguage = defaultLanguage;
        Status = status;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string Identifier { get; private set; }

    public string Name { get; private set; }

    public string TimeZone { get; private set; }

    public string DefaultLanguage { get; private set; }

    public CompanyStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Company Create(
        string identifier,
        string name,
        string timeZone,
        string defaultLanguage,
        DateTimeOffset now,
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZone);

        if (!SupportedLanguages.Contains(defaultLanguage))
        {
            throw new ArgumentException("The language is not supported.", nameof(defaultLanguage));
        }

        return new Company(
            id ?? Guid.CreateVersion7(),
            identifier.Trim().ToLowerInvariant(),
            name.Trim(),
            timeZone.Trim(),
            defaultLanguage,
            CompanyStatus.Active,
            now.ToUniversalTime());
    }
}
