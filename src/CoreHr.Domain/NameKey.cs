namespace CoreHr.Domain;

/// <summary>How something named by typing its name, such as a position in an imported file, is matched.</summary>
public static class NameKey
{
    /// <summary>The name without regard to case, accents or outer spaces; null when no name can be that text.</summary>
    public static string? Of(string? typed) =>
        TextInput.Clean(typed, int.MaxValue) is { } cleaned ? TextInput.Searchable(cleaned) : null;
}
