using System.Buffers.Binary;

namespace DualRoster.ClubBranding;

internal sealed record ClubLogoPng(byte[] Bytes, int Width, int Height)
{
    internal const int MaximumBytes = 8 * 1024 * 1024;
    internal const uint MaximumDimension = 2048;
    private static readonly byte[] Magic = { 137, 80, 78, 71, 13, 10, 26, 10 };
    private const uint Header = 0x49484452;
    private const uint Palette = 0x504c5445;
    private const uint Transparency = 0x74524e53;
    private const uint Data = 0x49444154;
    private const uint End = 0x49454e44;

    internal static bool TryRead(ReadOnlySpan<byte> bytes, out ClubLogoPng? png)
    {
        png = null;
        if (bytes.Length is < 45 or > MaximumBytes || !bytes.StartsWith(Magic) ||
            !TryHeader(bytes.Slice(Magic.Length, 25), out var width, out var height))
            return false;
        using var copy = new MemoryStream(bytes.Length);
        copy.Write(bytes[..33]);
        if (!CopyPixels(bytes[33..], copy)) return false;
        png = new ClubLogoPng(copy.ToArray(), width, height);
        return true;
    }

    private static bool TryHeader(ReadOnlySpan<byte> chunk, out int width, out int height)
    {
        var rawWidth = BinaryPrimitives.ReadUInt32BigEndian(chunk[8..]);
        var rawHeight = BinaryPrimitives.ReadUInt32BigEndian(chunk[12..]);
        width = (int)rawWidth;
        height = (int)rawHeight;
        return BinaryPrimitives.ReadUInt32BigEndian(chunk) == 13 &&
               BinaryPrimitives.ReadUInt32BigEndian(chunk[4..]) == Header &&
               rawWidth is > 0 and <= MaximumDimension && rawHeight is > 0 and <= MaximumDimension &&
               ValidColourDepth(chunk[16], chunk[17]) && chunk[18] == 0 && chunk[19] == 0 && chunk[20] <= 1;
    }

    private static bool ValidColourDepth(byte depth, byte colour) => colour switch
    {
        0 => depth is 1 or 2 or 4 or 8 or 16,
        3 => depth is 1 or 2 or 4 or 8,
        2 or 4 or 6 => depth is 8 or 16,
        _ => false
    };

    private static bool CopyPixels(ReadOnlySpan<byte> source, Stream output)
    {
        var seenImageData = false;
        while (source.Length >= 12)
        {
            var payload = BinaryPrimitives.ReadUInt32BigEndian(source);
            if (payload > source.Length - 12) return false;
            var chunk = source[..(12 + (int)payload)];
            var type = BinaryPrimitives.ReadUInt32BigEndian(source[4..]);
            source = source[chunk.Length..];
            if (type == End)
            {
                if (!seenImageData || payload != 0 || !source.IsEmpty) return false;
                output.Write(chunk);
                return true;
            }
            if (type == Data) seenImageData = true;
            if (type is Palette or Transparency && seenImageData) return false;
            if (type is Data or Palette or Transparency) output.Write(chunk);
            else if ((chunk[4] & 0x20) == 0) return false;
        }
        return false;
    }
}
