namespace CoreHr.Domain.Tests;

public sealed class ImageFileTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF, 0xE0];

    [Fact]
    public void A_png_and_a_jpeg_are_recognized_by_their_content()
    {
        var png = ImageFile.Check([.. PngSignature, 1], 100, out var pngType);
        var jpeg = ImageFile.Check([.. JpegSignature, 1], 100, out var jpegType);

        Assert.Equal((ImageCheck.Valid, "image/png", ImageCheck.Valid, "image/jpeg"), (png, pngType, jpeg, jpegType));
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'></svg>")]
    [InlineData("GIF89a")]
    [InlineData("imagen.png")]
    [InlineData("")]
    public void What_does_not_start_like_a_png_or_a_jpeg_is_not_an_image(string content)
    {
        var check = ImageFile.Check(System.Text.Encoding.UTF8.GetBytes(content), 100, out var contentType);

        Assert.Equal((ImageCheck.NotAnImage, null), (check, contentType));
    }

    [Fact]
    public void The_limit_is_the_one_given_so_each_caller_has_its_own()
    {
        byte[] data = [.. PngSignature, .. new byte[92]];

        Assert.Equal(100, data.Length);
        Assert.Equal(ImageCheck.Valid, ImageFile.Check(data, 100, out _));
        Assert.Equal(ImageCheck.TooLarge, ImageFile.Check(data, 99, out var contentType));
        Assert.Null(contentType);
    }

    [Fact]
    public void A_file_too_large_is_refused_before_looking_at_what_it_is()
    {
        Assert.Equal(ImageCheck.TooLarge, ImageFile.Check(new byte[101], 100, out _));
    }
}
