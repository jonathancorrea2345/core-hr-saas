using CoreHr.Domain.News;
using CoreHr.Infrastructure.Employees;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.News;

/// <summary>A piece of news in a list: the beginning of its text, never the whole.</summary>
public sealed record NewsRow(Guid Id, string Title, string Excerpt, bool Truncated, DateTimeOffset CreatedAt, bool HasImage);

public sealed record NewsPage(IReadOnlyList<NewsRow> Rows, int Total);

/// <summary>A piece of news with its whole text.</summary>
public sealed record NewsDetail(
    Guid Id, string Title, string Body, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version, bool HasImage);

/// <summary>The image of a news item, or only that it has not changed. <see cref="ETag"/> is a quoted validator of this version of it.</summary>
public sealed record NewsImageRead(PhotoReadStatus Status, string? ContentType = null, byte[]? Data = null, string? ETag = null);

/// <summary>What the people of a company read. The company comes from the signed-in account.</summary>
public sealed class NewsQueries(MutableTenantContext tenant, CoreHrDbContext context)
{
    public const int PageSize = 20;

    /// <summary>The characters of the text a list shows.</summary>
    public const int ExcerptLength = 200;

    /// <summary>One page of the news, the newest first.</summary>
    public async Task<NewsPage> ListAsync(int page, CancellationToken cancellationToken)
    {
        _ = tenant.TenantId ?? throw new InvalidOperationException("Reading the news needs the company of the caller.");

        // The tenant filter and Row-Level Security leave only the news of the company.
        var total = await context.NewsItems.CountAsync(cancellationToken);
        var rows = await context.NewsItems.AsNoTracking()
            .OrderByDescending(news => news.CreatedAt).ThenByDescending(news => news.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(news => new
            {
                news.Id,
                news.Title,
                Excerpt = news.Body.Substring(0, news.Body.Length < ExcerptLength ? news.Body.Length : ExcerptLength),
                Truncated = news.Body.Length > ExcerptLength,
                news.CreatedAt,
                HasImage = context.NewsImages.Any(image => image.NewsId == news.Id),
            })
            .ToListAsync(cancellationToken);

        return new NewsPage([.. rows.Select(row => new NewsRow(row.Id, row.Title, row.Excerpt, row.Truncated, row.CreatedAt, row.HasImage))], total);
    }

    /// <summary>The image of a news item. The same answer, not found, for news of another company, without image or that does not exist.</summary>
    /// <param name="newsId">The news whose image is asked for.</param>
    /// <param name="knownETag">The validator the caller already holds, if any; the bytes are not read when it still matches.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<NewsImageRead> ReadImageAsync(Guid newsId, string? knownETag, CancellationToken cancellationToken)
    {
        _ = tenant.TenantId ?? throw new InvalidOperationException("Reading the news needs the company of the caller.");

        // The tenant filter and Row-Level Security leave only the images of the company.
        var version = await context.NewsImages.AsNoTracking()
            .Where(image => image.NewsId == newsId)
            .Select(image => new { image.ContentType, image.UpdatedAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (version is null)
        {
            return new NewsImageRead(PhotoReadStatus.NotFound);
        }

        var eTag = $"\"{version.UpdatedAt.UtcTicks:x}\"";
        if (knownETag == eTag)
        {
            return new NewsImageRead(PhotoReadStatus.NotModified, ETag: eTag);
        }

        var data = await context.NewsImages.AsNoTracking()
            .Where(image => image.NewsId == newsId)
            .Select(image => image.Data)
            .SingleOrDefaultAsync(cancellationToken);

        return data is null
            ? new NewsImageRead(PhotoReadStatus.NotFound)
            : new NewsImageRead(PhotoReadStatus.Found, version.ContentType, data, eTag);
    }

    /// <summary>A piece of news, or null when the company has none like it, whatever the reason.</summary>
    public Task<NewsDetail?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        _ = tenant.TenantId ?? throw new InvalidOperationException("Reading the news needs the company of the caller.");

        return context.NewsItems.AsNoTracking()
            .Where(news => news.Id == id)
            .Select(news => new NewsDetail(
                news.Id, news.Title, news.Body, news.CreatedAt, news.UpdatedAt, news.Version,
                context.NewsImages.Any(image => image.NewsId == news.Id)))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
