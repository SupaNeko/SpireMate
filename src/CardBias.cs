using System;

namespace SpireMate;

internal static class CardBias
{
    // Natural score units, symmetric and continuous at neutral. The endpoints
    // are eligibility rules, not floats that another score could outweigh.
    internal static float Delta(int value) => value is <= -100 or >= 100 or 0 ? 0f :
        2f * MathF.Log((100f + value) / (100f - value));

    internal static bool Keep(int? offset, bool hasForced) =>
        hasForced ? offset == 100 : offset != -100;
}
