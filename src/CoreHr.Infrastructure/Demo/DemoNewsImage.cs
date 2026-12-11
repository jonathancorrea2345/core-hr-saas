using System.IO.Compression;

namespace CoreHr.Infrastructure.Demo;

/// <summary>Draws the pictures of the demo news, so the demo needs no binary files: a PNG with a diagonal gradient.</summary>
internal static class DemoNewsImage
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly uint[] CrcTable = BuildCrcTable();

    public static byte[] Gradient(int width, int height, (byte R, byte G, byte B) from, (byte R, byte G, byte B) to)
    {
        // Every row starts with the filter type, 0 meaning none, followed by the three bytes of each pixel.
        var raw = new byte[height * (1 + (width * 3))];
        var position = 0;
        for (var y = 0; y < height; y++)
        {
            raw[position++] = 0;
            for (var x = 0; x < width; x++)
            {
                var share = (x + y) / (double)(width + height - 2);
                raw[position++] = Mix(from.R, to.R, share);
                raw[position++] = Mix(from.G, to.G, share);
                raw[position++] = Mix(from.B, to.B, share);
            }
        }

        using var file = new MemoryStream();
        file.Write(Signature);
        // 8 bits per channel, color type 2 (RGB), the only compression, filter and interlace methods there are, none used.
        WriteChunk(file, "IHDR", [.. Int(width), .. Int(height), 8, 2, 0, 0, 0]);
        WriteChunk(file, "IDAT", Compress(raw));
        WriteChunk(file, "IEND", []);

        return file.ToArray();
    }

    private static byte Mix(byte from, byte to, double share) => (byte)Math.Round(from + ((to - from) * share));

    // Only the bits of each byte are wanted, so a build that checks overflow must not stop on the cast.
    private static byte[] Int(int value) => unchecked([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static void WriteChunk(Stream file, string type, byte[] data)
    {
        var name = System.Text.Encoding.ASCII.GetBytes(type);
        file.Write(Int(data.Length));
        file.Write(name);
        file.Write(data);

        var crc = 0xFFFFFFFFu;
        foreach (var value in name.Concat(data))
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        file.Write(Int(unchecked((int)(crc ^ 0xFFFFFFFFu))));
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var value = n;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            }

            table[n] = value;
        }

        return table;
    }
}
