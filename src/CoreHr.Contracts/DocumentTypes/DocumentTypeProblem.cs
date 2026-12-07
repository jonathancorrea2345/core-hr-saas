namespace CoreHr.Contracts.DocumentTypes;

/// <summary>The titles of the problems the API answers, so a client can tell them apart without guessing at texts.</summary>
public static class DocumentTypeProblem
{
    public const string DuplicateNameTitle = "A document type with this name already exists.";

    public const string InUseTitle = "A document type used by employees cannot be deleted.";

    public const string NotFoundTitle = "The document type does not exist.";

    public const string InvalidNameTitle = "The name is required, has at most 100 characters and no control or invalid characters.";
}
