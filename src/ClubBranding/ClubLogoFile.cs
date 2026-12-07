using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DualRoster.ClubBranding;

internal static class ClubLogoFile
{
    internal static string? CareerPath(string root, string? slot, int seed, string? teamId)
    {
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(slot) || string.IsNullOrEmpty(teamId) ||
            slot.Any(character => character is < '0' or > '9')) return null;
        var teamKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(teamId)));
        var world = seed.ToString(CultureInfo.InvariantCulture);
        return Path.Combine(root, slot, "DualRoster", $"club-logo-{world}-{teamKey}.png");
    }

    internal static ClubLogoPng? Read(string path)
    {
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 45 or > ClubLogoPng.MaximumBytes)
            throw new InvalidDataException("The PNG file size is invalid.");
        var bytes = new byte[(int)stream.Length];
        var offset = 0;
        while (offset < bytes.Length)
        {
            var read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) throw new InvalidDataException("The PNG file is incomplete.");
            offset += read;
        }
        if (stream.ReadByte() != -1 || !ClubLogoPng.TryRead(bytes, out var png))
            throw new InvalidDataException("The file is not a supported PNG image.");
        return png;
    }

    internal static void Write(string path, byte[]? png)
    {
        if (png == null)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, png);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
