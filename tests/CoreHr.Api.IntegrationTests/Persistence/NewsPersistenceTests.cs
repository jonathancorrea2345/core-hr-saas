using CoreHr.Domain.Companies;
using CoreHr.Domain.News;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>The database keeps each company's news and images apart, and takes the image away with the news.</summary>
public class NewsPersistenceTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        var (companyA, newsA) = await CompanyWithNewsAsync();
        await CompanyWithNewsAsync();

        // The administrator bypasses Row-Level Security, so only the query filter applies here.
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, companyA);

        Assert.Equal([newsA.Id], await context.NewsItems.Select(news => news.Id).ToListAsync());
        Assert.Equal([newsA.Id], await context.NewsImages.Select(image => image.NewsId).ToListAsync());
    }

    [Fact]
    public async Task Row_level_security_hides_and_protects_another_companys_news_and_images()
    {
        var (companyA, newsA) = await CompanyWithNewsAsync();
        var (companyB, newsB) = await CompanyWithNewsAsync();
        await using var context = database.CreateAppContext(companyA);

        var ids = await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM news_items").ToListAsync();
        var images = await context.Database.SqlQuery<Guid>($"SELECT news_id AS \"Value\" FROM news_images").ToListAsync();
        var updated = await context.Database.ExecuteSqlAsync($"UPDATE news_items SET title = 'Stolen' WHERE id = {newsB.Id}");
        var deleted = await context.Database.ExecuteSqlAsync($"DELETE FROM news_items WHERE id = {newsB.Id}");
        var imageDeleted = await context.Database.ExecuteSqlAsync($"DELETE FROM news_images WHERE news_id = {newsB.Id}");
        context.Add(NewsItem.Create(companyB, "Intruder", "Text", Now));
        var inserted = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal([newsA.Id], ids);
        Assert.Equal([newsA.Id], images);
        Assert.Equal((0, 0, 0), (updated, deleted, imageDeleted));
        Assert.Equal(
            PostgresErrorCodes.InsufficientPrivilege,
            Assert.IsType<PostgresException>(inserted.InnerException).SqlState);
    }

    [Fact]
    public async Task An_image_cannot_point_at_the_news_of_another_company()
    {
        var (companyA, _) = await CompanyWithNewsAsync();
        var (companyB, _) = await CompanyWithNewsAsync();
        var withoutImage = NewsItem.Create(companyB, "No image", "Text", Now);
        await using (var other = database.CreateAppContext(companyB))
        {
            other.Add(withoutImage);
            await other.SaveChangesAsync();
        }

        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, companyA);
        context.Add(NewsImage.Create(companyA, withoutImage.Id, NewsImage.Png, [1], Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task Deleting_the_news_takes_its_image_with_it_as_the_application_role()
    {
        var (company, news) = await CompanyWithNewsAsync();
        await using (var context = database.CreateAppContext(company))
        {
            context.Remove(await context.NewsItems.SingleAsync());
            await context.SaveChangesAsync();
        }

        await using var check = DatabaseFixture.CreateContext(database.AdminConnectionString, company);
        Assert.Empty(await check.NewsImages.ToListAsync());
        Assert.DoesNotContain(news.Id, await check.NewsItems.Select(item => item.Id).ToListAsync());
    }

    [Fact]
    public async Task The_database_refuses_an_image_that_is_not_a_small_png_or_jpeg()
    {
        var (company, news) = await CompanyWithNewsAsync();
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();

        foreach (var (type, size) in new[] { ("image/gif", 10), ("image/png", 0), ("image/png", NewsImage.MaxBytes + 1) })
        {
            await using var command = new NpgsqlCommand(
                "UPDATE news_images SET content_type = @type, data = decode(repeat('00', @size), 'hex') WHERE news_id = @id", connection);
            command.Parameters.AddWithValue("type", type);
            command.Parameters.AddWithValue("size", size);
            command.Parameters.AddWithValue("id", news.Id);

            var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

            Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        }

        _ = company;
    }

    [Theory]
    [InlineData("news_items")]
    [InlineData("news_images")]
    public async Task The_application_role_has_only_data_access(string table)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM information_schema.role_table_grants "
            + $"WHERE table_name = '{table}' AND grantee = 'corehr_app'",
            connection);

        Assert.Equal("DELETE,INSERT,SELECT,UPDATE", await command.ExecuteScalarAsync() as string);
    }

    private async Task<(Guid CompanyId, NewsItem News)> CompanyWithNewsAsync()
    {
        var company = Company.Create($"news-{Guid.NewGuid():N}", "Company", "UTC", "en", Now);
        var news = NewsItem.Create(company.Id, "Title", "Text", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, news);
        await context.SaveChangesAsync();
        context.Add(NewsImage.Create(company.Id, news.Id, NewsImage.Png, [1, 2, 3], Now));
        await context.SaveChangesAsync();

        return (company.Id, news);
    }
}
