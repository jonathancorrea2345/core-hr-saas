using CoreHr.Domain.News;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.News;

/// <summary>A piece of news in a list: the beginning of its text, never the whole.</summary>
public sealed record NewsRow(Guid Id, string Title, string Excerpt, DateTimeOffset CreatedAt, bool HasImage);

public sealed record NewsPage(IReadOnlyList<NewsRow> Rows, int Total);

/// <summary>A piece of news with its whole text.</summary>
public sealed record NewsDetail(
    Guid Id, string Title, string Body, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version, bool HasImage);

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
                news.CreatedAt,
                HasImage = context.NewsImages.Any(image => image.NewsId == news.Id),
            })
            .ToListAsync(cancellationToken);

        return new NewsPage([.. rows.Select(row => new NewsRow(row.Id, row.Title, WholeCharacters(row.Excerpt), row.CreatedAt, row.HasImage))], total);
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

    // The cut may have fallen between the two halves of a character.
    private static string WholeCharacters(string excerpt) =>
        excerpt.Length > 0 && char.IsHighSurrogate(excerpt[^1]) ? excerpt[..^1] : excerpt;
}
