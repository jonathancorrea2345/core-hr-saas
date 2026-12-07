namespace CoreHr.Infrastructure.Persistence;

internal static class Collations
{
    /// <summary>
    /// Spanish alphabetical order, where the N with tilde is its own letter after N and other accents do not count. The
    /// default of the Alpine image compares code points, which puts accented
    /// letters after Z.
    /// </summary>
    public const string Alphabetical = "es-x-icu";
}
