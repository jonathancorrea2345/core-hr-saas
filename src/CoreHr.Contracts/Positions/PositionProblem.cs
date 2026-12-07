namespace CoreHr.Contracts.Positions;

/// <summary>The titles of the problems the API answers, so a client can tell them apart without guessing at texts.</summary>
public static class PositionProblem
{
    public const string DuplicateNameTitle = "A position with this name already exists.";

    public const string InUseTitle = "A position held by employees cannot be deleted.";

    public const string NotFoundTitle = "The position does not exist.";

    public const string InvalidNameTitle = "The name is required, has at most 100 characters and no control or invalid characters.";
}
