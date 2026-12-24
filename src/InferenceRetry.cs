namespace SpireMate;

// Monotonic game ticks. A budget belongs to exactly one live observation.
// The initial attempt plus three retries have 2.5, 5, 10 and 20 seconds.
internal sealed class InferenceRetry
{
    internal const int Limit = 3;
    internal int Retries { get; private set; }
    internal ulong Window => 2500UL << Retries;
    private ulong since;

    internal void Start(ulong now)
    {
        Retries = 0;
        since = now;
    }

    internal void BeginAttempt(ulong now) => since = now;
    internal bool Expired(ulong now) => now >= since && now - since >= Window;

    internal bool Advance(ulong now)
    {
        if (Retries >= Limit) return false;
        Retries++;
        since = now;
        return true;
    }
}
