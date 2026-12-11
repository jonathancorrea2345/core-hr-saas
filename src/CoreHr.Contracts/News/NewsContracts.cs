namespace CoreHr.Contracts.News;

/// <summary>The text of a piece of news. Editing also needs the <paramref name="Version"/> that was read.</summary>
public sealed record NewsRequest(string Title, string Body, int? Version = null);

/// <summary>A piece of news with its whole text. <paramref name="HasImage"/> says whether it has an image to fetch.</summary>
public sealed record NewsResponse(
    Guid Id, string Title, string Body, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version, bool HasImage);

/// <summary>A piece of news in a list: the beginning of its text instead of all of it.</summary>
public sealed record NewsSummaryResponse(Guid Id, string Title, string Excerpt, DateTimeOffset CreatedAt, bool HasImage);

/// <summary>One page of news, the newest first.</summary>
/// <param name="Total">How many pieces of news the company has, in all the pages.</param>
public sealed record NewsListResponse(IReadOnlyList<NewsSummaryResponse> Items, int Total, int Page, int PageSize);

/// <summary>What a list of news shows of each text.</summary>
public static class NewsLimits
{
    /// <summary>The characters of the text a list shows; a longer text is cut there. The API keeps the same number.</summary>
    public const int ExcerptLength = 200;
}

/// <summary>The titles of the problems the API answers, so a client can tell them apart without guessing at texts.</summary>
public static class NewsProblem
{
    /// <summary>The answer also lists each invalid field by name.</summary>
    public const string InvalidTitle = "The news is not valid.";

    public const string StaleTitle = "The news was changed by someone else.";

    public const string NotFoundTitle = "The news does not exist.";

    public const string ImageNotAnImageTitle = "The image must be a JPEG or PNG image.";

    public const string ImageTooLargeTitle = "The image is larger than 1 MB.";

    /// <summary>The fields a request can get wrong, as the answer names them.</summary>
    public static class Fields
    {
        public const string Title = "title";

        public const string Body = "body";

        public const string Version = "version";
    }
}
