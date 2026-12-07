namespace CoreHr.Infrastructure.Persistence;

internal static class Collations
{
    /// <summary>
    /// Alphabetical order across languages. The default of the Alpine image compares code points, which puts accented
    /// letters after Z.
    /// </summary>
    public const string Alphabetical = "und-x-icu";
}
