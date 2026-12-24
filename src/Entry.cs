#if !STS2_BETA
extern alias beta;
#endif
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Runs;

namespace SpireMate;

#if !STS2_BETA
[ModInitializer(nameof(Initialize))]
#endif
public static class Entry
{
    private static SceneTree? tree;
    private static ulong next;
    private static string lastError = "";
    private static ulong lastReport;

    public static void Initialize()
    {
        var build = MegaCrit.Sts2.Core.Debug.ReleaseInfoManager.Instance.ReleaseInfo;
        var mac = OperatingSystem.IsMacOS();
        var arch = RuntimeInformation.ProcessArchitecture;
        var profile = GameBuilds.Identify(build?.Version, build?.Commit, build?.MainAssemblyHash ?? 0, mac, arch);
#if STS2_BETA
        if (build == null || profile != GameBuild.Beta)
#else
        if (profile == GameBuild.Beta)
        {
            StartBeta();
            return;
        }
        if (build == null || profile != GameBuild.Stable)
#endif
        {
            Info($"Unsupported game build {build?.Version ?? "unknown"} ({build?.MainAssemblyHash}) " +
                $"commit={build?.Commit} macOS={mac} arch={arch}. AI disabled.");
            return;
        }
        if (mac) Info($"macOS preview arch={arch} build={build.Version} commit={build.Commit} hash={build.MainAssemblyHash}");
        var h = new Harmony("spiremate.coop");
        try
        {
            h.PatchAll(Assembly.GetExecutingAssembly());
            Info($"Loaded {typeof(Entry).Assembly.GetName().Version} for {build.Version} ({typeof(Entry).Assembly.GetName().Name})");
        }
        catch (Exception e)
        {
            h.UnpatchAll(h.Id);
            Error(e);
            throw;
        }
    }

#if !STS2_BETA
    // The game itself loads the manifest's extra_dlls on v0.115.0. v0.111.1
    // ignores the field, so keep the reference out of the stable JIT path.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void StartBeta()
    {
        if (typeof(beta::SpireMate.Entry).Assembly.GetName().Version != typeof(Entry).Assembly.GetName().Version)
            throw new InvalidOperationException("SpireMate files are from different releases. Reinstall the complete mod.");
        beta::SpireMate.Entry.Initialize();
    }
#endif

    internal static void Info(string message) => MegaCrit.Sts2.Core.Logging.Log.Info("[SpireMate] " + message);
    internal static void Error(Exception e)
    {
        var now = Time.GetTicksMsec();
        if (e.Message == lastError && now < lastReport + 5000) return;
        lastReport = now;
        lastError = e.Message;
        MegaCrit.Sts2.Core.Logging.Log.Error("[SpireMate] " + e);
    }

    [HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
    private static class Startup
    {
        static void Postfix(NMainMenu __instance)
        {
            var current = __instance.GetTree();
            if (tree == current) return;
            tree = current;
            tree.ProcessFrame += Tick;
            tree.Root.TreeExiting += Team.Release;
            Info("Ready");
        }
    }

    private static void Tick()
    {
        var now = Time.GetTicksMsec();
        try
        {
            // Sample each rendered frame so a short F8 press isn't lost between AI ticks.
            Inspector.ReadKey();
        }
        catch (Exception e) { Error(e); }
        if (now < next) return;
        next = now + 80;
        try
        {
            Team.Update(now);
            Journal.Tick();
            Inspector.Tick(now);
        }
        catch (Exception e) { Error(e); }
    }
}
