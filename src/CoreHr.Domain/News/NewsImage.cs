namespace CoreHr.Domain.News;

/// <summary>The image of a piece of news, kept whole as it was uploaded; a news item has at most one.</summary>
public sealed class NewsImage
{
    /// <summary>The largest image accepted: 1 MB.</summary>
    public const int MaxBytes = 1024 * 1024;

    public const string Png = ImageFile.Png;

    public const string Jpeg = ImageFile.Jpeg;

    // For EF Core.
    private NewsImage()
    {
    }

    /// <summary>The news the image belongs to.</summary>
    public Guid NewsId { get; private set; }

    public Guid TenantId { get; private set; }

    public string ContentType { get; private set; } = string.Empty;

    public byte[] Data { get; private set; } = [];

    public DateTimeOffset UpdatedAt { get; private set; }

    public static NewsImage Create(Guid tenantId, Guid newsId, string contentType, byte[] data, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty || newsId == Guid.Empty)
        {
            throw new ArgumentException("A tenant and a news item are required.");
        }

        var image = new NewsImage { TenantId = tenantId, NewsId = newsId };
        image.Replace(contentType, data, now);

        return image;
    }

    /// <summary>Puts a new image in place of the one kept. The caller has already checked it.</summary>
    public void Replace(string contentType, byte[] data, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(data);

        ContentType = contentType;
        Data = data;
        UpdatedAt = now.ToUniversalTime();
    }
}
