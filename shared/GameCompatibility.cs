using System.Security.Cryptography;

namespace DualRoster.Shared;

internal static class GameCompatibility
{
    internal const string SteamBuild = "27228874";
    internal const string AssemblySha256 = "177F96FF4896532CCB23F35FD158B0FF0C4C319CFA36A47FAD8BB8B1CB10040C";
    internal const string MetadataSha256 = "BEA0995893378A693EC9247BAFFF7AF64587177F807E1BDA16C913358F93E193";
    internal const string WorkshopFormat = "em2026-27228874-interop107-v1";

    internal static void RequireExactBuild(string gameRoot, string component)
    {
        if (!Matches(Path.Combine(gameRoot, "GameAssembly.dll"), AssemblySha256) ||
            !Matches(Path.Combine(gameRoot, "EsportsManager_Data", "il2cpp_data", "Metadata", "global-metadata.dat"), MetadataSha256))
            throw new NotSupportedException($"{component} requires verified native code and metadata for Steam build {SteamBuild}.");
    }

    private static bool Matches(string path, string expected)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return string.Equals(Convert.ToHexString(sha.ComputeHash(stream)), expected, StringComparison.Ordinal);
    }
}
