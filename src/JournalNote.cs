using System.Text.Json.Serialization;

namespace SpireMate;

internal static partial class Journal
{
    internal const byte Nick = 1, Adventure = 2, Battle = 3, Mode = 4, Timing = 5, Waiting = 6, ModelChoice = 7,
        TimeoutPopup = 8, CombatHold = 9;

    // Old saves and external tools still see the original human-readable Text.
    // Only the localized payload travels over the wire when available.
    internal record Note(uint Number, ulong Id, byte Kind, int Floor, int Turn, string Text,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Payload = null)
    {
        internal string Display => Phrase.Unpack(Payload) is { } message ? Phrase.Clip(message.ToString()) : Text;
        internal string WireText => Payload ?? Text;

        internal static Note Receive(uint number, ulong id, byte kind, int floor, int turn, string text)
        {
            if (kind is Adventure or Battle or TimeoutPopup && Phrase.Unpack(text) is { } message)
                return new Note(number, id, kind, floor, turn, Phrase.Clip(message.ToString()), text);
            return new Note(number, id, kind, floor, turn, text);
        }

        internal Note Restore() => Payload != null && Phrase.Unpack(Payload) == null
            ? this with { Payload = null } : this;
    }
}
