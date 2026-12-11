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

    public const string Png = ImageFile.Png;

    public const string Jpeg = ImageFile.Jpeg;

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
        return ImageFile.Check(data, MaxBytes, out contentType) switch
        {
            ImageCheck.Valid => PhotoCheck.Valid,
            ImageCheck.TooLarge => PhotoCheck.TooLarge,
            _ => PhotoCheck.NotAnImage,
        };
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
