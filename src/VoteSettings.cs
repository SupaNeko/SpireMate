using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SpireMate;

internal enum VoteMode { FollowHost, Independent }

// All AI seats share their host's local preferences. Peers can choose their
// own display language but cannot send preference changes to the host.
internal sealed class VoteSettings
{
    internal static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SpireMate", "settings.json");
    private static VoteSettings? local;
    internal static VoteSettings Local => local ??= new VoteSettings(SettingsPath);

    private readonly string path;
    private readonly JsonObject data = new();
    internal VoteMode RouteMode { get; private set; }
    internal VoteMode? SharedEventOverride { get; private set; }
    internal VoteMode SharedEventMode => SharedEventOverride ?? RouteMode;
    internal bool ContestRelics { get; private set; } = true;
    internal bool HostPicksUnknown { get; private set; }
    private readonly Dictionary<string, int> offsets = new(StringComparer.Ordinal);
    internal int Offset(string id) => offsets.GetValueOrDefault(id);
    internal int AdjustedCards => offsets.Count;
    internal string Language { get; private set; } = "auto";
    internal string? Problem { get; private set; }

    internal VoteSettings(string path)
    {
        this.path = path;
        try
        {
            if (!File.Exists(path)) return;
            data = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
                ?? throw new JsonException("Expected a SpireMate settings object.");
            RouteMode = ReadMode("routeMode") ?? VoteMode.FollowHost;
            SharedEventOverride = ReadMode("sharedEventMode");
            if (data["contestRelics"] is JsonValue flag && flag.TryGetValue<bool>(out var contest))
                ContestRelics = contest;
            if (data["hostPicksUnknown"] is JsonValue manual && manual.TryGetValue<bool>(out var enabled))
                HostPicksUnknown = enabled;
            if (data["cardOffsets"] is JsonObject weights)
                foreach (var (id, node) in weights)
                    if (!string.IsNullOrWhiteSpace(id) && node is JsonValue value && value.TryGetValue<int>(out int score)
                        && score is >= -100 and <= 100 and not 0) offsets[id] = score;
            if (data["language"] is JsonValue setting && setting.TryGetValue<string>(out var language)
                && language is "zh" or "en" or "ja") Language = language;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        {
            // A duplicate JSON property can leave a partially materialized object.
            // Leave the file alone until the host explicitly changes an option.
            data = new JsonObject();
            offsets.Clear();
            RouteMode = VoteMode.FollowHost;
            SharedEventOverride = null;
            ContestRelics = true;
            HostPicksUnknown = false;
            Problem = e.Message;
        }
    }

    private VoteMode? ReadMode(string key)
    {
        if (!data.TryGetPropertyValue(key, out var node)) return null;
        if (node is JsonValue value && value.TryGetValue<string>(out string? text))
        {
            if (text == "followHost") return VoteMode.FollowHost;
            if (text == "independent") return VoteMode.Independent;
            if (key == "sharedEventMode" && text == "sameAsRoute") return null;
        }
        Problem = "Unknown " + key;
        return null;
    }

    internal void SelectRoute(VoteMode mode)
    {
        RouteMode = mode;
        Save();
    }

    internal void SelectSharedEvent(VoteMode? mode)
    {
        SharedEventOverride = mode;
        Save();
    }

    internal void SelectContestRelics(bool contest)
    {
        ContestRelics = contest;
        Save();
    }

    internal void SelectHostPicksUnknown(bool enabled)
    {
        HostPicksUnknown = enabled;
        Save();
    }

    internal void SetOffset(string id, int offset)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        int next = Math.Clamp(offset, -100, 100);
        if (Offset(id) == next && Problem == null) return;
        if (next == 0) offsets.Remove(id);
        else offsets[id] = next;
        SaveOffsets();
    }

    internal void ClearOffsets()
    {
        offsets.Clear();
        SaveOffsets();
    }

    private void SaveOffsets()
    {
        // Keep entries for the other game branch even when its cards
        // are absent locally. An unmodified card needs no disk entry.
        var stored = new JsonObject();
        foreach (var pair in offsets) stored[pair.Key] = pair.Value;
        data["cardOffsets"] = stored;
        Save();
    }

    // Display preference for this computer, independent of host privileges.
    internal void SelectLanguage(string language)
    {
        if (language is not ("auto" or "zh" or "en" or "ja")) return;
        Language = language;
        data["language"] = language;
        Save(languageOnly: true);
    }

    private void Save(bool languageOnly = false)
    {
        if (!languageOnly)
        {
            data["contestRelics"] = ContestRelics;
            data["hostPicksUnknown"] = HostPicksUnknown;
            data["routeMode"] = RouteMode == VoteMode.Independent ? "independent" : "followHost";
            data["sharedEventMode"] = SharedEventOverride switch
            {
                VoteMode.Independent => "independent",
                VoteMode.FollowHost => "followHost",
                _ => "sameAsRoute"
            };
        }
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp, data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, overwrite: true);
            Problem = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A read-only config must not prevent this lobby from using its choices.
            Problem = e.Message;
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
