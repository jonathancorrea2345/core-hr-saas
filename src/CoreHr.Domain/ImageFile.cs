namespace CoreHr.Domain;

/// <summary>What <see cref="ImageFile.Check"/> found in a file.</summary>
public enum ImageCheck
{
    Valid,
    NotAnImage,
    TooLarge,
}

/// <summary>
/// The check every uploaded image goes through. Only JPEG and PNG are accepted, and they are told apart by what the file
/// starts with, never by its name or by the type the sender declared. Each caller gives the largest size it accepts.
/// </summary>
public static class ImageFile
{
    public const string Png = "image/png";

    public const string Jpeg = "image/jpeg";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    /// <summary>Tells whether the file is an image that can be kept and, if so, its content type.</summary>
    public static ImageCheck Check(ReadOnlySpan<byte> data, int maxBytes, out string? contentType)
    {
        contentType = null;
        if (data.Length > maxBytes)
        {
            return ImageCheck.TooLarge;
        }

        if (data.StartsWith(PngSignature))
        {
            contentType = Png;
        }
        else if (data.StartsWith(JpegSignature))
        {
            contentType = Jpeg;
        }

        return contentType is null ? ImageCheck.NotAnImage : ImageCheck.Valid;
    }
}
