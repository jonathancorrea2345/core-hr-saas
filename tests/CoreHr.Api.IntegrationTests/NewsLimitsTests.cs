using CoreHr.Contracts.News;
using CoreHr.Domain.News;

namespace CoreHr.Api.IntegrationTests;

public class NewsLimitsTests
{
    [Fact]
    public void The_web_and_the_api_agree_on_the_limits_of_the_news()
    {
        Assert.Equal(NewsItem.MaxTitleLength, NewsLimits.MaxTitleLength);
        Assert.Equal(NewsItem.MaxBodyLength, NewsLimits.MaxBodyLength);
        Assert.Equal(NewsImage.MaxBytes, NewsLimits.MaxImageBytes);
    }
}
