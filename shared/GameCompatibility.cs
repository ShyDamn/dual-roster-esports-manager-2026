using System.Security.Cryptography;

namespace DualRoster.Shared;

internal static class GameCompatibility
{
    internal const string SteamBuild = "27263881";
    internal const string AssemblySha256 = "3180B63B9E5D0109BECDCEAD3633353323CD2A308A39DD2EDB55974FB6C8A214";
    internal const string MetadataSha256 = "ADDF05C6FBBDFBBF54380877F6CC8E97D15F887C7872413D3550373646D0CF21";
    internal const string WorkshopFormat = "em2026-27263881-interop106-v1";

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
