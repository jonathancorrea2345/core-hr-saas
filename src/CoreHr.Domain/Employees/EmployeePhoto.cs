namespace CoreHr.Domain.Employees;

/// <summary>What <see cref="EmployeePhoto.Check"/> found in a file.</summary>
public enum PhotoCheck
{
    Valid,
    NotAnImage,
    TooLarge,
}

/// <summary>
/// The photo of an employee, kept whole as it was uploaded. Only JPEG and PNG up to <see cref="MaxBytes"/> are accepted,
/// and they are told apart by what the file starts with, never by its name or by the type the sender declared.
/// </summary>
public sealed class EmployeePhoto
{
    /// <summary>The largest photo accepted: 500 KB.</summary>
    public const int MaxBytes = 500 * 1024;

    public const string Png = "image/png";

    public const string Jpeg = "image/jpeg";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    private EmployeePhoto()
    {
    }

    /// <summary>The employee the photo belongs to; an employee has at most one.</summary>
    public Guid EmployeeId { get; private set; }

    public Guid TenantId { get; private set; }

    public string ContentType { get; private set; } = string.Empty;

    public byte[] Data { get; private set; } = [];

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Tells whether the file is a photo that can be kept and, if so, its content type.</summary>
    public static PhotoCheck Check(ReadOnlySpan<byte> data, out string? contentType)
    {
        contentType = null;
        if (data.Length > MaxBytes)
        {
            return PhotoCheck.TooLarge;
        }

        if (data.StartsWith(PngSignature))
        {
            contentType = Png;
        }
        else if (data.StartsWith(JpegSignature))
        {
            contentType = Jpeg;
        }

        return contentType is null ? PhotoCheck.NotAnImage : PhotoCheck.Valid;
    }

    public static EmployeePhoto Create(Guid tenantId, Guid employeeId, string contentType, byte[] data, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty || employeeId == Guid.Empty)
        {
            throw new ArgumentException("A tenant and an employee are required.");
        }

        var photo = new EmployeePhoto { TenantId = tenantId, EmployeeId = employeeId };
        photo.Replace(contentType, data, now);

        return photo;
    }

    /// <summary>Puts a new image in place of the one kept. The caller has already checked it with <see cref="Check"/>.</summary>
    public void Replace(string contentType, byte[] data, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(data);

        ContentType = contentType;
        Data = data;
        UpdatedAt = now.ToUniversalTime();
    }
}
