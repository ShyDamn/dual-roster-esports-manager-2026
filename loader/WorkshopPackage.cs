using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using DualRoster.Shared;

namespace DualRoster.Workshop;

// Steam's EItemState values. Kept independent of Unity so the download gate can be tested.
internal enum PackageState { Unsubscribed, WaitingForDownload, Ready }

internal sealed record WorkshopPackage
{
    internal const ulong ItemId = 3819071177;
    internal const string GameHash = GameCompatibility.AssemblySha256;
    internal const string Compatibility = GameCompatibility.WorkshopFormat;
    private const int MaxManifestBytes = 16 * 1024;
    private const int MaxAssemblyBytes = 32 * 1024 * 1024;
    private const string AssemblyName = "DualRoster.dll";
    public int Schema { get; init; }
    public int LoaderApi { get; init; }
    public int BootstrapApi { get; init; }
    public ulong WorkshopId { get; init; }
    [JsonPropertyName("GameHash")]
    public string PackageGameHash { get; init; } = "";
    public string CompatibilityId { get; init; } = "";
    public string Version { get; init; } = "";
    public string Sha256 { get; init; } = "";

    internal static PackageState State(uint flags)
    {
        if ((flags & 1) == 0) return PackageState.Unsubscribed;
        // Installed=4, NeedsUpdate=8, Downloading=16, DownloadPending=32.
        return (flags & 4) != 0 && (flags & (8 | 16 | 32)) == 0
            ? PackageState.Ready : PackageState.WaitingForDownload;
    }

    internal static WorkshopPackage Read(string directory, string? expectedManifestSha256 = null)
    {
        var path = Path.Combine(RuntimeDirectory(directory), "workshop-loader.json");
        var bytes = ReadBounded(path, MaxManifestBytes);
        if (expectedManifestSha256 != null && !MatchesHash(bytes, expectedManifestSha256))
            throw new InvalidDataException("Workshop manifest checksum mismatch.");
        var content = bytes.AsMemory();
        if (content.Span.StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) content = content[3..];
        using var document = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 8 });
        var manifest = document.RootElement;
        if (manifest.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid Workshop manifest.");
        var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in manifest.EnumerateObject())
            if (!fields.Add(field.Name)) throw new InvalidDataException("Duplicate Workshop manifest field.");

        var package = manifest.Deserialize<WorkshopPackage>()
            ?? throw new InvalidDataException("Missing Workshop manifest.");
        if (package.Schema != 1 || package.LoaderApi != 1 || package.BootstrapApi != 1 || package.WorkshopId != ItemId ||
            !string.Equals(package.PackageGameHash, GameHash, StringComparison.OrdinalIgnoreCase) ||
            package.CompatibilityId != Compatibility || !System.Version.TryParse(package.Version, out _) ||
            !IsSha256(package.Sha256))
            throw new InvalidDataException("Incompatible Workshop package. Check the item's installation notes.");
        if (fields.Contains("GameMetadataHash") &&
            (!manifest.TryGetProperty("GameMetadataHash", out var metadata) || metadata.ValueKind != JsonValueKind.String ||
             !string.Equals(metadata.GetString(), GameCompatibility.MetadataSha256, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The Workshop package is for different game metadata.");
        return package;
    }

    // Load a verified snapshot so Steam can replace its files while the game is running.
    // The cache is never used as an offline fallback when Steam reports an unsubscribe.
    internal string Snapshot(string directory, string cacheRoot)
    {
        var bytes = ReadBounded(Path.Combine(RuntimeDirectory(directory), AssemblyName), MaxAssemblyBytes);
        if (!IsSha256(Sha256) || !MatchesHash(bytes, Sha256))
            throw new InvalidDataException("Workshop DLL checksum mismatch. Wait for Steam to finish downloading.");

        cacheRoot = Path.GetFullPath(cacheRoot);
        Directory.CreateDirectory(cacheRoot);
        RequireDirectory(cacheRoot);
        var cache = Path.Combine(cacheRoot, Sha256.ToUpperInvariant());
        var target = Path.Combine(cache, AssemblyName);
        if (Directory.Exists(cache))
        {
            RequireDirectory(cache);
            // The plugin loader scans a directory, so extra entries must stay outside the returned path.
            if (!ContainsOnlyAssembly(cache, target))
                Directory.Move(cache, Path.Combine(cacheRoot, Sha256.ToUpperInvariant() + ".quarantine-" + Guid.NewGuid().ToString("N")));
        }
        Directory.CreateDirectory(cache);
        RequireDirectory(cache);
        if (!ContainsOnlyAssembly(cache, target)) throw new InvalidDataException("Unexpected files in the Workshop cache.");
        if (File.Exists(target) && new FileInfo(target).Length == bytes.Length &&
            MatchesHash(ReadBounded(target, MaxAssemblyBytes), Sha256)) return cache;

        var temp = Path.Combine(cacheRoot, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var staging = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                staging.Write(bytes);
                staging.Flush(flushToDisk: true);
            }
            File.Move(temp, target, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        if (!ContainsOnlyAssembly(cache, target)) throw new InvalidDataException("Unexpected files in the Workshop cache.");
        return cache;
    }

    private static string RuntimeDirectory(string directory)
    {
        if (!Path.IsPathFullyQualified(directory)) throw new InvalidDataException("Workshop package path must be absolute.");
        var root = Path.GetFullPath(directory);
        RequireDirectory(root);
        var runtime = Path.Combine(root, "runtime");
        RequireDirectory(runtime);
        return runtime;
    }

    private static void RequireDirectory(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Expected an ordinary Workshop directory.");
    }

    private static bool ContainsOnlyAssembly(string directory, string target)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            if (!entry.Equals(target, StringComparison.Ordinal) || !IsRegularFile(entry)) return false;
        return true;
    }

    private static bool IsRegularFile(string path) =>
        (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) == 0;

    private static byte[] ReadBounded(string path, int maxBytes)
    {
        if (!IsRegularFile(path)) throw new InvalidDataException("Expected an ordinary Workshop file.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var length = stream.Length;
        if (length <= 0 || length > maxBytes) throw new InvalidDataException("Invalid Workshop file size.");
        var bytes = new byte[(int)length];
        var offset = 0;
        while (offset < bytes.Length)
        {
            var read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) throw new InvalidDataException("Workshop file changed while being read.");
            offset += read;
        }
        if (stream.ReadByte() != -1) throw new InvalidDataException("Workshop file changed while being read.");
        return bytes;
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool MatchesHash(byte[] bytes, string expected) =>
        Convert.ToHexString(SHA256.HashData(bytes)).Equals(expected, StringComparison.OrdinalIgnoreCase);
}
