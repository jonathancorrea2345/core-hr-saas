using CoreHr.Domain;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.News;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.News;

public enum NewsStatus
{
    Done,

    /// <summary>No such news in the company: one of another company is as missing as one that does not exist.</summary>
    NotFound,

    /// <summary>Someone else changed the news after it was read.</summary>
    Stale,

    /// <summary>The file is not a JPEG or PNG image.</summary>
    NotAnImage,

    /// <summary>The image is larger than <see cref="NewsImage.MaxBytes"/>.</summary>
    TooLarge,
}

public sealed record NewsResult(NewsStatus Status, NewsDetail? News = null);

/// <summary>
/// What a company does to its news. Each change and its audit entry are saved together, and the audit entry never holds
/// the text. The caller must have checked the role of the account and the text.
/// </summary>
public sealed class NewsAdministration(MutableTenantContext tenant, CoreHrDbContext context)
{
    /// <summary>Publishes a piece of news. The text must already be valid: the endpoint checks it.</summary>
    public async Task<NewsDetail> CreateAsync(Guid accountId, string title, string body, CancellationToken cancellationToken)
    {
        var news = NewsItem.Create(CompanyId(), title, body, DateTimeOffset.UtcNow);
        context.NewsItems.Add(news);
        Record(accountId, AuditEntry.NewsCreated, news.Id);
        await context.SaveChangesAsync(cancellationToken);

        return new NewsDetail(news.Id, news.Title, news.Body, news.CreatedAt, news.UpdatedAt, news.Version, HasImage: false);
    }

    /// <summary>Changes the text of the news that was read at <paramref name="version"/>. The text must already be valid.</summary>
    public async Task<NewsStatus> EditAsync(
        Guid accountId, Guid id, string title, string body, int version, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var news = await LockAsync(id, cancellationToken);
        if (news is null)
        {
            return NewsStatus.NotFound;
        }

        if (news.Version != version)
        {
            return NewsStatus.Stale;
        }

        if (news.Edit(title, body, DateTimeOffset.UtcNow))
        {
            Record(accountId, AuditEntry.NewsEdited, news.Id);
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return NewsStatus.Done;
    }

    /// <summary>Deletes the news for good, with its image.</summary>
    public async Task<NewsStatus> DeleteAsync(Guid accountId, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var news = await LockAsync(id, cancellationToken);
        if (news is null)
        {
            return NewsStatus.NotFound;
        }

        // The database takes the image away with the news.
        context.NewsItems.Remove(news);
        Record(accountId, AuditEntry.NewsDeleted, news.Id);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return NewsStatus.Done;
    }

    /// <summary>Puts the image of the news in place of the one it had. What it is comes from its content.</summary>
    public async Task<NewsStatus> ChangeImageAsync(Guid accountId, Guid id, byte[] data, CancellationToken cancellationToken)
    {
        switch (ImageFile.Check(data, NewsImage.MaxBytes, out var contentType))
        {
            case ImageCheck.TooLarge:
                return NewsStatus.TooLarge;
            case ImageCheck.NotAnImage:
                return NewsStatus.NotAnImage;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // The news row stays locked, so two first images at once cannot both insert and a delete cannot slip in between.
        var news = await LockAsync(id, cancellationToken);
        if (news is null)
        {
            return NewsStatus.NotFound;
        }

        var now = DateTimeOffset.UtcNow;
        var image = await context.NewsImages.SingleOrDefaultAsync(found => found.NewsId == id, cancellationToken);
        if (image is null)
        {
            context.NewsImages.Add(NewsImage.Create(news.TenantId, id, contentType!, data, now));
        }
        else
        {
            image.Replace(contentType!, data, now);
        }

        Record(accountId, AuditEntry.NewsEdited, id);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return NewsStatus.Done;
    }

    /// <summary>Takes the image off the news. A news without one stays as it is, and nothing is audited.</summary>
    public async Task<NewsStatus> RemoveImageAsync(Guid accountId, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(id, cancellationToken) is null)
        {
            return NewsStatus.NotFound;
        }

        var image = await context.NewsImages.SingleOrDefaultAsync(found => found.NewsId == id, cancellationToken);
        if (image is not null)
        {
            context.NewsImages.Remove(image);
            Record(accountId, AuditEntry.NewsEdited, id);
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return NewsStatus.Done;
    }

    // The row stays locked until the change is saved, so two edits cannot both pass the check of the version.
    // The tenant filter and Row-Level Security leave only this company's news.
    private Task<NewsItem?> LockAsync(Guid id, CancellationToken cancellationToken)
    {
        CompanyId();

        return context.NewsItems
            .FromSql($"SELECT * FROM news_items WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
    }

    private void Record(Guid accountId, string action, Guid newsId) =>
        context.AuditEntries.Add(AuditEntry.Create(
            CompanyId(), accountId, DateTimeOffset.UtcNow, action, subjectId: newsId));

    private Guid CompanyId() =>
        tenant.TenantId ?? throw new InvalidOperationException("Administering news needs the company of the caller.");
}

public static class NewsExtensions
{
    /// <summary>Registers what a company does to its news and what its people read.</summary>
    public static IServiceCollection AddNews(this IServiceCollection services) =>
        services.AddScoped<NewsAdministration>().AddScoped<NewsQueries>();
}
