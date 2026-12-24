using System.Runtime.InteropServices;

namespace SpireMate;

internal enum GameBuild { Unknown, Stable, Beta }

internal static class GameBuilds
{
    // Steam ships separate managed assemblies for each platform. For the Mac
    // preview pin the same game source revision, not a Windows artifact hash.
    // This only selects our own bindings. Never modify the game's release data.
    internal static GameBuild Identify(string? version, string? commit, int hash, bool mac, Architecture arch)
    {
        if (mac && arch is not (Architecture.Arm64 or Architecture.X64)) return GameBuild.Unknown;
        return version switch
        {
            "v0.111.1" when (mac ? commit == "cc1f9462" : hash == 28247836) => GameBuild.Stable,
            "v0.115.0" when (mac ? commit == "5b7e59a8" : hash == 241414375) => GameBuild.Beta,
            _ => GameBuild.Unknown
        };
    }
}
