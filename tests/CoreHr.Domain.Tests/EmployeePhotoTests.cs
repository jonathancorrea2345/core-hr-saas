using CoreHr.Domain.Employees;

namespace CoreHr.Domain.Tests;

public sealed class EmployeePhotoTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF, 0xE0];

    [Fact]
    public void A_png_is_recognized_by_its_content()
    {
        var check = EmployeePhoto.Check([.. PngSignature, 1, 2, 3], out var contentType);

        Assert.Equal((PhotoCheck.Valid, "image/png"), (check, contentType));
    }

    [Fact]
    public void A_jpeg_is_recognized_by_its_content()
    {
        var check = EmployeePhoto.Check([.. JpegSignature, 1, 2, 3], out var contentType);

        Assert.Equal((PhotoCheck.Valid, "image/jpeg"), (check, contentType));
    }

    [Theory]
    [InlineData("hello, this is text named photo.png")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [InlineData("GIF89a....")]
    public void Anything_else_is_not_an_image_whatever_its_name(string content)
    {
        var check = EmployeePhoto.Check(System.Text.Encoding.UTF8.GetBytes(content), out var contentType);

        Assert.Equal((PhotoCheck.NotAnImage, null), (check, contentType));
    }

    [Fact]
    public void Nothing_is_not_an_image()
    {
        Assert.Equal(PhotoCheck.NotAnImage, EmployeePhoto.Check([], out _));
    }

    [Fact]
    public void Half_a_signature_is_not_an_image()
    {
        Assert.Equal(PhotoCheck.NotAnImage, EmployeePhoto.Check(PngSignature[..4], out _));
    }

    [Fact]
    public void Five_hundred_kilobytes_fit_and_one_byte_more_does_not()
    {
        var fits = new byte[EmployeePhoto.MaxBytes];
        PngSignature.CopyTo(fits, 0);
        var tooBig = new byte[EmployeePhoto.MaxBytes + 1];
        PngSignature.CopyTo(tooBig, 0);

        Assert.Equal((PhotoCheck.Valid, PhotoCheck.TooLarge), (EmployeePhoto.Check(fits, out _), EmployeePhoto.Check(tooBig, out _)));
    }

    [Fact]
    public void The_photo_keeps_what_it_was_made_with_and_replaces_it_whole()
    {
        var tenant = Guid.NewGuid();
        var employee = Guid.NewGuid();
        var first = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var photo = EmployeePhoto.Create(tenant, employee, "image/png", [.. PngSignature, 1], first);

        photo.Replace("image/jpeg", [.. JpegSignature, 9], first.AddHours(1));

        Assert.Equal((tenant, employee, "image/jpeg", first.AddHours(1)), (photo.TenantId, photo.EmployeeId, photo.ContentType, photo.UpdatedAt));
        Assert.Equal((byte[])[.. JpegSignature, 9], photo.Data);
    }

    [Fact]
    public void A_photo_needs_a_company_and_an_employee()
    {
        Assert.Throws<ArgumentException>(() => EmployeePhoto.Create(Guid.Empty, Guid.NewGuid(), "image/png", [1], DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => EmployeePhoto.Create(Guid.NewGuid(), Guid.Empty, "image/png", [1], DateTimeOffset.UtcNow));
    }
}
