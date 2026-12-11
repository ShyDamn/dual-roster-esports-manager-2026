using System.Security.Cryptography;

namespace DualRoster.Shared;

internal static class GameCompatibility
{
    internal const string SteamBuild = "27286806";
    internal const string AssemblySha256 = "113052D6870F565315DFF41B768818C78C7623C552411D584B96C26BBE06EA56";
    internal const string MetadataSha256 = "F8239FAAFCC6F1B9D26EBD2340CE9FD6F288A3F6D4B1C58DC991EC5AE19D3FA0";
    internal const string WorkshopFormat = "em2026-27286806-interop106-v1";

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
