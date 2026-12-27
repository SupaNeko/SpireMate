using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace SpireMate;

// The numeric order of these two enums is also the order of the lobby pickers.
// Persist the names so adding a new picker option cannot change saved choices.
internal enum RunModel { Classic, Universal }
internal enum CombatTiming { Immediate, AfterHumans, Smart }

internal sealed record LocalMate(string Character, string Name, CombatTiming Timing);

internal sealed record LocalParty(RunModel Model, IReadOnlyList<LocalMate> Seats)
{
    internal const int Capacity = 3;

    internal JsonObject ToJson()
    {
        var seats = new JsonArray();
        foreach (var mate in Seats)
            seats.Add(new JsonObject
            {
                ["character"] = mate.Character,
                ["name"] = mate.Name,
                ["timing"] = mate.Timing.ToString()
            });
        return new JsonObject { ["model"] = Model.ToString(), ["seats"] = seats };
    }

    // Read only data. Character IDs are resolved against the active game's
    // supported roster, and names go through the ordinary lobby input filter.
    internal static LocalParty? Read(JsonNode? data)
    {
        static string Field(JsonObject obj, string key) =>
            obj[key] is JsonValue v && v.TryGetValue<string>(out var text) ? text : "";

        try
        {
            if (data is not JsonObject obj || obj["seats"] is not JsonArray { Count: > 0 and <= Capacity } seats)
                return null;
            var list = new List<LocalMate>(seats.Count);
            foreach (var node in seats)
            {
                if (node is not JsonObject seat) return null;
                var timing = Field(seat, "timing") switch
                {
                    nameof(CombatTiming.Smart) => CombatTiming.Smart,
                    nameof(CombatTiming.AfterHumans) => CombatTiming.AfterHumans,
                    _ => CombatTiming.Immediate
                };
                list.Add(new(Field(seat, "character"), Field(seat, "name"), timing));
            }
            var model = Field(obj, "model") == nameof(RunModel.Universal) ? RunModel.Universal : RunModel.Classic;
            return new LocalParty(model, list);
        }
        catch (ArgumentException) { return null; } // Duplicate fields in a hand-edited preset.
    }
}
