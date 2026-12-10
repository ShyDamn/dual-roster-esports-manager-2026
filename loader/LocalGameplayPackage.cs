using System.Text.Json;
using DualRoster.Shared;

namespace DualRoster.Workshop;

internal sealed record LocalGameplayPackage(string Root, WorkshopPackage Package)
{
    internal static LocalGameplayPackage? TryRead(string gameRoot)
    {
        var modRoot = Path.Combine(gameRoot, "DualRoster");
        var receiptPath = Path.Combine(modRoot, "compatibility.json");
        if (!File.Exists(receiptPath)) return null;

        try
        {
            RejectReparsePoint(modRoot);
            RejectReparsePoint(receiptPath);
            using var stream = File.OpenRead(receiptPath);
            if (stream.Length is 0 or > 16_384) throw new InvalidDataException("Invalid local receipt size.");
            var receipt = JsonSerializer.Deserialize<LocalReceipt>(stream);
            if (receipt is not { Schema: 1, LocalRuntimeLayout: 1 } ||
                receipt.GameHash != GameCompatibility.AssemblySha256 ||
                receipt.GameMetadataHash != GameCompatibility.MetadataSha256) return null;
            if (receipt.LocalManifestSha256 is not { Length: 64 } || !receipt.LocalManifestSha256.All(Uri.IsHexDigit))
                throw new InvalidDataException("The local runtime receipt does not identify a verified manifest.");

            var root = Path.Combine(modRoot, "local-runtime");
            var package = WorkshopPackage.Read(root, receipt.LocalManifestSha256);
            if (!string.Equals(package.Sha256, receipt.LocalGameplaySha256, StringComparison.OrdinalIgnoreCase) ||
                package.Version != receipt.Version)
                throw new InvalidDataException("The local runtime does not match the installation receipt.");
            return new LocalGameplayPackage(root, package);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            Loader.Logger.LogWarning($"Local runtime verification failed: {error.Message}");
            return null;
        }
    }

    private static void RejectReparsePoint(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Reparse points are not allowed in local runtime paths.");
    }

    private sealed class LocalReceipt
    {
        public int Schema { get; set; }
        public int LocalRuntimeLayout { get; set; }
        public string? GameHash { get; set; }
        public string? GameMetadataHash { get; set; }
        public string? Version { get; set; }
        public string? LocalManifestSha256 { get; set; }
        public string? LocalGameplaySha256 { get; set; }
    }
}
