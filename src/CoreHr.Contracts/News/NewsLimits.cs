namespace CoreHr.Contracts.News;

/// <summary>What the API accepts as a piece of news, for the places that limit the input before sending it.</summary>
public static class NewsLimits
{
    public const int MaxTitleLength = 120;

    public const int MaxBodyLength = 5000;

    /// <summary>The largest image accepted: 1 MB.</summary>
    public const int MaxImageBytes = 1024 * 1024;
}
