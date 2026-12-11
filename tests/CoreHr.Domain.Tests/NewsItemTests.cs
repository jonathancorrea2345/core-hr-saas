using CoreHr.Domain.News;

namespace CoreHr.Domain.Tests;

public class NewsItemTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(2);

    [Fact]
    public void A_news_item_starts_at_version_one_with_cleaned_text()
    {
        var news = NewsItem.Create(Guid.NewGuid(), "  Office closed  ", "  First line\r\nSecond line  ", Now);

        Assert.Equal("Office closed", news.Title);
        Assert.Equal("First line\nSecond line", news.Body);
        Assert.Equal(1, news.Version);
        Assert.Equal(Now, news.CreatedAt);
        Assert.Equal(Now, news.UpdatedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    [InlineData("two\u2028lines")]
    [InlineData("two\u2029lines")]
    public void A_title_must_be_one_line_of_text(string? title) =>
        Assert.False(NewsItem.IsValidTitle(title));

    [Fact]
    public void Every_kind_of_line_break_in_the_body_becomes_a_plain_one()
    {
        var news = NewsItem.Create(Guid.NewGuid(), "Title", "one\u2028two\u2029three\rfour", Now);

        Assert.Equal("one\ntwo\nthree\nfour", news.Body);
    }

    [Fact]
    public void A_title_has_at_most_120_characters()
    {
        Assert.True(NewsItem.IsValidTitle(new string('a', 120)));
        Assert.False(NewsItem.IsValidTitle(new string('a', 121)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n  ")]
    [InlineData("bell\u0007")]
    public void A_body_must_have_text_and_no_control_characters(string? body) =>
        Assert.False(NewsItem.IsValidBody(body));

    [Fact]
    public void A_body_keeps_its_line_breaks_and_has_at_most_5000_characters()
    {
        Assert.True(NewsItem.IsValidBody("one\n\ntwo\tthree"));
        Assert.True(NewsItem.IsValidBody(new string('a', 5000)));
        Assert.False(NewsItem.IsValidBody(new string('a', 5001)));
    }

    [Fact]
    public void Editing_changes_the_text_and_the_version()
    {
        var news = NewsItem.Create(Guid.NewGuid(), "Old", "Old body", Now);

        var changed = news.Edit("New", "New body", Later);

        Assert.True(changed);
        Assert.Equal(("New", "New body", 2, Later), (news.Title, news.Body, news.Version, news.UpdatedAt));
        Assert.Equal(Now, news.CreatedAt);
    }

    [Fact]
    public void Editing_with_the_same_text_changes_nothing()
    {
        var news = NewsItem.Create(Guid.NewGuid(), "Title", "Body", Now);

        var changed = news.Edit(" Title ", "Body\r\n", Later);

        Assert.False(changed);
        Assert.Equal((1, Now), (news.Version, news.UpdatedAt));
    }

    [Fact]
    public void An_invalid_text_is_refused()
    {
        var news = NewsItem.Create(Guid.NewGuid(), "Title", "Body", Now);

        Assert.Throws<ArgumentException>(() => NewsItem.Create(Guid.NewGuid(), " ", "Body", Now));
        Assert.Throws<ArgumentException>(() => news.Edit("Title", "", Later));
        Assert.Equal(("Title", "Body", 1), (news.Title, news.Body, news.Version));
    }

    [Fact]
    public void A_company_is_required()
    {
        Assert.Throws<ArgumentException>(() => NewsItem.Create(Guid.Empty, "Title", "Body", Now));
    }

    [Fact]
    public void An_image_is_kept_whole_with_its_type_and_replaced_as_a_whole()
    {
        var image = NewsImage.Create(Guid.NewGuid(), Guid.NewGuid(), NewsImage.Png, [1, 2, 3], Now);

        image.Replace(NewsImage.Jpeg, [4, 5], Later);

        Assert.Equal((NewsImage.Jpeg, Later), (image.ContentType, image.UpdatedAt));
        Assert.Equal(new byte[] { 4, 5 }, image.Data);
        Assert.Equal(1024 * 1024, NewsImage.MaxBytes);
    }
}
