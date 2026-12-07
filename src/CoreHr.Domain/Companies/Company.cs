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
        ValidateConfiguration(name, timeZone, defaultLanguage);

        return new Company(
            id ?? Guid.CreateVersion7(),
            identifier.Trim().ToLowerInvariant(),
            name.Trim(),
            timeZone.Trim(),
            defaultLanguage,
            CompanyStatus.Active,
            now.ToUniversalTime());
    }

    /// <summary>
    /// Edits the configuration. The identifier is not part of it and never changes.
    /// Every value is validated before any is applied, so a rejected edit leaves the company as it was.
    /// </summary>
    /// <returns>The fields that actually changed; empty when the values were already the same.</returns>
    public IReadOnlyList<CompanyChange> Configure(string name, string timeZone, string defaultLanguage)
    {
        ValidateConfiguration(name, timeZone, defaultLanguage);

        var changes = new List<CompanyChange>();
        AddChange(changes, "name", Name, name.Trim());
        AddChange(changes, "time_zone", TimeZone, timeZone.Trim());
        AddChange(changes, "default_language", DefaultLanguage, defaultLanguage);

        Name = name.Trim();
        TimeZone = timeZone.Trim();
        DefaultLanguage = defaultLanguage;

        return changes;
    }

    /// <returns>False when the company was already suspended.</returns>
    /// <summary>The calendar day it is for the company at <paramref name="now"/>, in its time zone.</summary>
    public DateOnly Today(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(TimeZone)).DateTime);

    public bool Suspend() => ChangeStatus(CompanyStatus.Suspended);

    /// <returns>False when the company was already active.</returns>
    public bool Reactivate() => ChangeStatus(CompanyStatus.Active);

    private bool ChangeStatus(CompanyStatus status)
    {
        if (Status == status)
        {
            return false;
        }

        Status = status;

        return true;
    }

    private static void AddChange(List<CompanyChange> changes, string field, string oldValue, string newValue)
    {
        if (oldValue != newValue)
        {
            changes.Add(new CompanyChange(field, oldValue, newValue));
        }
    }

    private static void ValidateConfiguration(string name, string timeZone, string defaultLanguage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZone);

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZone.Trim(), out _))
        {
            throw new ArgumentException("The time zone does not exist.", nameof(timeZone));
        }

        if (!SupportedLanguages.Contains(defaultLanguage))
        {
            throw new ArgumentException("The language is not supported.", nameof(defaultLanguage));
        }
    }
}
