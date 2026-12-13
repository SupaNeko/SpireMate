using System;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Runs;

namespace SpireMate;

[ModInitializer(nameof(Initialize))]
public static class Entry
{
    private static SceneTree? tree;
    private static ulong next;
    private static string lastError = "";
    private static ulong lastReport;

    public static void Initialize()
    {
        var build = MegaCrit.Sts2.Core.Debug.ReleaseInfoManager.Instance.ReleaseInfo;
        if (build is not { Version: "v0.111.1", MainAssemblyHash: 28247836 })
        {
            Info($"Unsupported game build {build?.Version ?? "unknown"}. Expected v0.111.1 (cc1f9462). AI disabled.");
            return;
        }
        var h = new Harmony("spiremate.coop");
        try
        {
            h.PatchAll(Assembly.GetExecutingAssembly());
            Info("Loaded " + typeof(Entry).Assembly.GetName().Version);
        }
        catch (Exception e)
        {
            h.UnpatchAll(h.Id);
            Error(e);
            throw;
        }
    }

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
