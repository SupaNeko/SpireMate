using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using SpireMate;

int count = 0;
void Check(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
    count++;
}

// These are binding and portability checks on the build machine, not proof
// that a particular Mac install loads the mod or joins a Windows lobby.
foreach (var (version, commit, hash, build) in new[]
{
    ("v0.111.1", "cc1f9462", 28247836, GameBuild.Stable),
    ("v0.115.0", "5b7e59a8", 241414375, GameBuild.Beta)
})
{
    Check(GameBuilds.Identify(version, commit, hash, false, Architecture.X64) == build, "PC binding");
    Check(GameBuilds.Identify(version, commit, hash + 1, false, Architecture.X64) == GameBuild.Unknown, "PC hash mismatch");
    foreach (var arch in new[] { Architecture.X64, Architecture.Arm64 })
    {
        Check(GameBuilds.Identify(version, commit, hash + 1, true, arch) == build, "Mac build with a different binary");
        Check(GameBuilds.Identify(version, "unseen", hash, true, arch) == GameBuild.Unknown, "Mac unknown revision");
        Check(GameBuilds.Identify(version, null, hash, true, arch) == GameBuild.Unknown, "Mac missing revision");
        Check(GameBuilds.Identify("v0.999.0", commit, hash, true, arch) == GameBuild.Unknown, "Unknown release");
        Check(GameBuilds.Identify(null, commit, hash, true, arch) == GameBuild.Unknown, "Missing release");
    }
    Check(GameBuilds.Identify(version, commit, hash, true, Architecture.X86) == GameBuild.Unknown, "Mac unsupported CPU");
}

foreach (string path in new[] { "bin/Release/net9.0/SpireMate.dll", "bin/Beta/net9.0/SpireMateBeta.dll" })
{
    using var file = File.OpenRead(path);
    using var pe = new PEReader(file);
    var header = pe.PEHeaders.CorHeader ?? throw new InvalidOperationException("Missing managed header");
    Check(pe.PEHeaders.CoffHeader.Machine == Machine.I386 && header.Flags.HasFlag(CorFlags.ILOnly) &&
        (header.Flags & (CorFlags.Requires32Bit | CorFlags.Prefers32Bit | CorFlags.NativeEntryPoint)) == 0 &&
        header.ManagedNativeHeaderDirectory.Size == 0, "Expected portable IL in " + path);
    var meta = pe.GetMetadataReader();
    Check(!meta.MethodDefinitions.Any(h => meta.GetMethodDefinition(h).Attributes.HasFlag(MethodAttributes.PinvokeImpl)),
        "Native dependency in " + path);
    Check(!meta.TypeReferences.Any(h => meta.GetString(meta.GetTypeReference(h).Namespace) == "System.Runtime.Intrinsics.X86"),
        "Direct x86 intrinsic in " + path);
    Console.WriteLine($"Portable IL verified: {path}");
}
Console.WriteLine($"Passed {count} build checks.");
