using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpireMate;

// A literal has no arguments. Templates always have an array, even when
// empty. Names and other player-controlled strings can never become keys.
internal sealed record Phrase([property: JsonPropertyName("v")] string Value,
    [property: JsonPropertyName("a")] Phrase[]? Arguments = null)
{
    private const string Prefix = "\u001eSM1:";
    internal const int MaxBytes = 1023; // SpireMateNotice's 10-bit byte count
    private static readonly JsonSerializerOptions json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, MaxDepth = 16
    };

    public static implicit operator Phrase(string text) => new(text);
    public static implicit operator Phrase(int number) => new(number.ToString(CultureInfo.InvariantCulture));
    public static implicit operator Phrase(uint number) => new(number.ToString(CultureInfo.InvariantCulture));

    internal static Phrase Game(string table, string key, string fallback, string suffix = "") =>
        new("@", [table, key, fallback, suffix]);
    internal static Phrase List(IEnumerable<Phrase> items) => new("/", items.ToArray());

    public override string ToString()
    {
        if (Arguments == null) return Value;
        if (Value == "@") return Locale.GameTerm(Arguments[0].Value, Arguments[1].Value, Arguments[2].Value) + Arguments[3].Value;
        if (Value == "/") return string.Join(" / ", Arguments.Select(arg => arg.ToString()));
        return Locale.T(Value, Arguments.Select(arg => arg.ToString()).ToArray());
    }

    private bool Valid()
    {
        if (Value == null) return false;
        if (Arguments == null) return true;
        if (Value == "@") return Arguments.Length == 4 && Arguments.All(arg => arg is { Value: not null, Arguments: null });
        return (Value == "/" || Locale.Has(Value)) && Arguments.All(arg => arg != null && arg.Valid());
    }

    // Oversized modded choices fall back to the captured display text. Never
    // truncate a structured message, or allow it to block a gameplay action.
    internal string? Pack()
    {
        if (Arguments == null) return null;
        try
        {
            string payload = Prefix + JsonSerializer.Serialize(this, json);
            return Encoding.UTF8.GetByteCount(payload) <= MaxBytes ? payload : null;
        }
        catch (JsonException) { return null; }
    }

    internal static Phrase? Unpack(string? payload)
    {
        if (payload == null || !payload.StartsWith(Prefix, StringComparison.Ordinal) ||
            payload.Length > MaxBytes || Encoding.UTF8.GetByteCount(payload) > MaxBytes) return null;
        try
        {
            var phrase = JsonSerializer.Deserialize<Phrase>(payload.AsSpan(Prefix.Length), json);
            return phrase?.Arguments != null && phrase.Valid() ? phrase : null;
        }
        catch (JsonException) { return null; }
    }

    internal static string Clip(string text)
    {
        if (text.Length <= 200) return text;
        return text[..(char.IsHighSurrogate(text[198]) ? 198 : 199)] + "…";
    }
}

internal sealed partial class Team
{
    private static Phrase M(string key, params Phrase[] args) => new(key, args);
}
