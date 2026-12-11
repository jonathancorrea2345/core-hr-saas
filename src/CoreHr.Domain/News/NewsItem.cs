namespace CoreHr.Domain.News;

/// <summary>A piece of news a company publishes for its people: a title and a plain text.</summary>
public sealed class NewsItem
{
    public const int MaxTitleLength = 120;

    public const int MaxBodyLength = 5000;

    // For EF Core.
    private NewsItem()
    {
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Body { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Changes with every edit, so whoever edits can tell that someone else did first.</summary>
    public int Version { get; private set; }

    public static NewsItem Create(Guid tenantId, string title, string body, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant is required.", nameof(tenantId));
        }

        return new NewsItem
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Title = ValidTitle(title),
            Body = ValidBody(body),
            CreatedAt = now.ToUniversalTime(),
            UpdatedAt = now.ToUniversalTime(),
            Version = 1,
        };
    }

    /// <summary>Whether a title is acceptable: one line of text with at most <see cref="MaxTitleLength"/> characters.</summary>
    public static bool IsValidTitle(string? title) =>
        TextInput.Clean(title, MaxTitleLength) is { } cleaned && !HasLineSeparator(cleaned);

    /// <summary>Whether a text is acceptable: not blank and with at most <see cref="MaxBodyLength"/> characters, line breaks included.</summary>
    public static bool IsValidBody(string? body) => TextInput.CleanMultiline(body, MaxBodyLength) is not null;

    /// <summary>Gives the news another text, with the same rules as when it was created. False when it changes nothing.</summary>
    public bool Edit(string title, string body, DateTimeOffset now)
    {
        var newTitle = ValidTitle(title);
        var newBody = ValidBody(body);
        if (newTitle == Title && newBody == Body)
        {
            return false;
        }

        Title = newTitle;
        Body = newBody;
        UpdatedAt = now.ToUniversalTime();
        Version++;

        return true;
    }

    // U+2028 and U+2029 are not control characters, but they break a line all the same.
    private static bool HasLineSeparator(string text) => text.Contains('\u2028') || text.Contains('\u2029');

    private static string ValidTitle(string title) =>
        TextInput.Clean(title, MaxTitleLength) is { } cleaned && !HasLineSeparator(cleaned) ? cleaned : throw new ArgumentException(
            $"The title is required, has at most {MaxTitleLength} characters, one line and no control characters.", nameof(title));

    private static string ValidBody(string body) =>
        TextInput.CleanMultiline(body, MaxBodyLength) ?? throw new ArgumentException(
            $"The text is required and has at most {MaxBodyLength} characters.", nameof(body));
}
