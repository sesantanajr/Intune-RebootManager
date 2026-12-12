using System.Buffers.Binary;
using System.Security.Cryptography;

namespace RebootManager.Core.Branding;

public enum ImageFormat
{
    Unknown,
    Png,
    Jpeg,
    Ico,
}

public sealed record ImageCheck(bool IsValid, ImageFormat Format, int Width, int Height, string Sha256, string? Error);

/// <summary>Validates branding images by content (signature bytes and header), never by extension alone.</summary>
public static class ImageValidator
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxDimension = 4096;

    public static ImageCheck Check(ReadOnlySpan<byte> data, string? expectedSha256 = null)
    {
        var sha = Convert.ToHexString(SHA256.HashData(data));
        if (data.Length == 0)
        {
            return Fail("Empty file.");
        }

        if (data.Length > MaxBytes)
        {
            return Fail($"Larger than {MaxBytes / 1024} KB.");
        }

        if (!string.IsNullOrEmpty(expectedSha256) && !string.Equals(expectedSha256, sha, StringComparison.OrdinalIgnoreCase))
        {
            return Fail("SHA-256 does not match the policy.");
        }

        var (format, w, h) = ReadHeader(data);
        if (format == ImageFormat.Unknown)
        {
            return Fail("Not a PNG, JPEG or ICO image.");
        }

        if (w <= 0 || h <= 0 || w > MaxDimension || h > MaxDimension)
        {
            return Fail($"Invalid dimensions {w}x{h} (maximum {MaxDimension}).");
        }

        return new ImageCheck(true, format, w, h, sha, null);

        ImageCheck Fail(string error) => new(false, ImageFormat.Unknown, 0, 0, sha, error);
    }

    internal static (ImageFormat, int, int) ReadHeader(ReadOnlySpan<byte> d)
    {
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (d.Length >= 24 && d[..8].SequenceEqual(png) && d.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return (ImageFormat.Png, (int)Math.Min(int.MaxValue, BinaryPrimitives.ReadUInt32BigEndian(d.Slice(16, 4))),
                (int)Math.Min(int.MaxValue, BinaryPrimitives.ReadUInt32BigEndian(d.Slice(20, 4))));
        }

        if (d.Length >= 4 && d[0] == 0xFF && d[1] == 0xD8)
        {
            var i = 2;
            while (i + 9 < d.Length)
            {
                if (d[i] != 0xFF)
                {
                    return (ImageFormat.Unknown, 0, 0);
                }

                var marker = d[i + 1];
                if (marker == 0xFF)
                {
                    i++;
                    continue;
                }

                var len = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(i + 2, 2));
                var isSof = marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;
                if (isSof)
                {
                    return (ImageFormat.Jpeg, BinaryPrimitives.ReadUInt16BigEndian(d.Slice(i + 7, 2)), BinaryPrimitives.ReadUInt16BigEndian(d.Slice(i + 5, 2)));
                }

                if (len < 2)
                {
                    return (ImageFormat.Unknown, 0, 0);
                }

                i += 2 + len;
            }

            return (ImageFormat.Unknown, 0, 0);
        }

        if (d.Length >= 22 && d[0] == 0 && d[1] == 0 && d[2] == 1 && d[3] == 0)
        {
            var count = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(4, 2));
            if (count == 0 || d.Length < 6 + (16 * count))
            {
                return (ImageFormat.Unknown, 0, 0);
            }

            int bestW = 0, bestH = 0;
            for (var k = 0; k < count; k++)
            {
                var e = d.Slice(6 + (16 * k), 16);
                var w = e[0] == 0 ? 256 : e[0];
                var h = e[1] == 0 ? 256 : e[1];
                var size = BinaryPrimitives.ReadUInt32LittleEndian(e.Slice(8, 4));
                var offset = BinaryPrimitives.ReadUInt32LittleEndian(e.Slice(12, 4));
                if (offset + (long)size > d.Length)
                {
                    return (ImageFormat.Unknown, 0, 0);
                }

                if (w > bestW)
                {
                    bestW = w;
                    bestH = h;
                }
            }

            return (ImageFormat.Ico, bestW, bestH);
        }

        return (ImageFormat.Unknown, 0, 0);
    }
}
