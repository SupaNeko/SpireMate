using System;
using System.IO;
using System.Linq;
using System.Collections.Concurrent;
using SpireMate.Neural;
using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Events;
using SpireHost.Driver;
using SpireHost.Obs.Encoding;
using SpireHost.Obs.Vocab;

namespace SpireMate;

// Only immutable observations and private inference state leave the main thread.
// The host loads ordinary numeric weights from this mod's directory. No subprocess.
internal sealed class Policy : IDisposable
{
    private sealed class Cache
    {
        private WeakReference<Actor>? model;
        private CancellationToken? reading;
        internal Actor Get(string directory, string name, CancellationToken cancel)
        {
            // Share a healthy load, never hold a lock during disk I/O. A stuck
            // reader cannot permanently block the next retry or another seat.
            lock (this)
            {
                while (reading is { IsCancellationRequested: false })
                {
                    cancel.ThrowIfCancellationRequested();
                    Monitor.Wait(this, 100);
                }
                cancel.ThrowIfCancellationRequested();
                if (model != null && model.TryGetTarget(out var cached)) return cached;
                reading = cancel;
            }
            try
            {
                var loaded = new Actor(directory, name, cancel);
                lock (this)
                {
                    cancel.ThrowIfCancellationRequested();
                    model = new WeakReference<Actor>(loaded);
                }
                return loaded;
            }
            finally
            {
                lock (this)
                {
                    if (reading == cancel) reading = null;
                    Monitor.PulseAll(this);
                }
            }
        }
    }
    private static readonly ConcurrentDictionary<string, Cache> networks = new();
    private readonly string role;
    private Observation.CycleMemory memory = new();
    private Observation.CycleMemory? speculative;
    private Task<(Actor Model, ObsEncoder Encoder)> loading;
    private CancellationTokenSource lifetime = new();
    private readonly InferenceRetry retry = new();
    private bool reload;
    private bool pending;
    private DecisionKind kind;
    internal bool LastTimedOut { get; private set; }
    internal bool Pending(DecisionKind type) => pending && kind == type;
    private readonly RunContext episode;
    private Task<float[]>? inference;
    private EventOption[]? requestedButtons;
    private object?[]? requestedItems;
    private (uint actionId, int floor, int turn, ulong shape) requested;
    private int sequence;
    private int previous = -1;
    private int failures;
    private int disposed;
    internal bool Disabled => Volatile.Read(ref disposed) != 0;
    internal string Status => Disabled ? "Fallback" : reload ? "Restart" :
        pending && retry.Retries != 0 ? "Retrying" : loading.IsCompletedSuccessfully ? "SpireNet" : "Loading";

    internal static string DirectoryPath => Path.Combine(
        Path.GetDirectoryName(typeof(Policy).Assembly.Location)
            ?? throw new DirectoryNotFoundException("Missing SpireMate installation directory"), "models");

    internal Policy(Team team, RunModel model)
    {
        role = model == RunModel.Universal ? "UNIVERSAL" : team.Bot.Character.Id.Entry;
        episode = new RunContext(team.Run, new EpisodeCounters());
        loading = StartLoad();
    }

    private Task<(Actor Model, ObsEncoder Encoder)> StartLoad()
    {
        var token = lifetime.Token;
        return Task.Run(() => Load(token), token);
    }

    private (Actor Model, ObsEncoder Encoder) Load(CancellationToken token)
    {
        string directory = DirectoryPath;
        var model = networks.GetOrAdd(Path.Combine(directory, role), _ => new Cache()).Get(directory, role, token);
        token.ThrowIfCancellationRequested();
        var vocab = ReadVocab();
        if (vocab.Hash != model.VocabHash) throw new InvalidDataException("Incompatible vocabulary");
        var settings = EncoderOptions.FromResetFlags(model.Flags, 0, -1);
        if (role != "UNIVERSAL") settings.KnownDrawPositions = false;
        return (model, new ObsEncoder(vocab, new Templates()) { CatalogHash = model.CatalogHash, Options = settings });
    }

    // Each encoder owns its mutable lookup caches. The UI uses only an
    // immutable snapshot of the same card vocabulary, even during a retry.
    internal static VocabSet ReadVocab()
    {
        using var resource = typeof(Policy).Assembly.GetManifestResourceStream("SpireMate.vocab.json")
            ?? throw new InvalidDataException("Missing vocabulary");
        using var reader = new StreamReader(resource);
        return VocabSet.FromJson(CanonicalJson.Parse(reader.ReadToEnd()));
    }

    private float[] Predict(byte[] frame, int seq, int prev, Actor model, Observation.CycleMemory localMemory,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var input = new Observation(frame, model).Encode(localMemory, prev);
        return model.Scores(input, out _, token);
    }

    internal void InvalidateCombatDecision()
    {
        if (pending && requested.turn >= 0) Discard();
    }

    internal void InvalidateCardChoice()
    {
        if (pending && kind is (DecisionKind.CardSelect or DecisionKind.CardReward)) Discard();
    }

    private void Discard()
    {
        if (inference != null) AbandonWorker(false);
        Finish();
        previous = -1;
    }

    // A detached task must never write to live state or report a late failure.
    private static void Observe(Task? task)
    {
        if (task == null || task.IsCompletedSuccessfully || task.IsCanceled) return;
        _ = task.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void AbandonWorker(bool includeLoad)
    {
        lifetime.Cancel();
        lifetime.Dispose();
        lifetime = new();
        Observe(inference);
        inference = null;
        speculative = null;
        if (includeLoad) Observe(loading);
    }

    private void Finish()
    {
        pending = false;
        requestedButtons = null;
        requestedItems = null;
        inference = null;
        speculative = null;
    }

    private bool Timeout(ulong now, bool load)
    {
        AbandonWorker(load);
        if (retry.Advance(now))
        {
            Entry.Info($"Inference retry {retry.Retries}/{InferenceRetry.Limit} role={role} kind={kind} " +
                $"stage={(load ? "load" : "score")} timeoutMs={retry.Window}");
            if (load) loading = StartLoad();
            return false;
        }
        // A new request recreates the encoder and inference state. Cached
        // immutable weights may be reused. Never poison the rest of the run.
        LastTimedOut = reload = true;
        failures = 0;
        previous = -1;
        memory = new();
        Finish();
        Entry.Info($"Inference exhausted role={role} kind={kind} retries={retry.Retries}");
        return true;
    }

    // false = still thinking, true with row -1 = use the fallback rules.
    internal bool TryChoose(Decision decision, int turn, ulong now, out int row)
        => Evaluate(decision, turn, now, false, out row, out _);

    // The joint combat policy scores the unfiltered legal list first. The
    // caller may execute a different row or none, so never commit its argmax.
    internal bool TryScores(Decision decision, int turn, ulong now, out float[]? scores)
        => Evaluate(decision, turn, now, true, out _, out scores);

    private bool Evaluate(Decision decision, int turn, ulong now, bool joint, out int row, out float[]? scores)
    {
        row = -1;
        scores = null;
        LastTimedOut = false;
        if (Disabled) return true;
        bool load = false;
        try
        {
            // Other seats' votes must not restart a decision. Map regeneration
            // and each shared event page invalidate old answers, even with the same option indices.
            uint revision = decision.Kind switch
            {
                DecisionKind.Treasure or DecisionKind.CardReward => 0U,
                DecisionKind.Event when decision.Context is EventContext { IsShared: true } =>
                    Team.Manager.EventSynchronizer._pageIndex,
                // Personal pages are identified by their actual option objects.
                // A different player's choice must not reset our timeout budget.
                DecisionKind.Event => 0U,
                DecisionKind.Map => (uint)Team.Manager.MapSelectionSynchronizer.MapGenerationCount,
                _ => Team.Manager.ActionQueueSet.NextActionId
            };
            var key = (revision, episode.Run.TotalFloor, turn, decision.ShapeHash());
            bool sameButtons = requestedButtons == null || decision.Context is EventContext current &&
                current.Event.CurrentOptions.SequenceEqual(requestedButtons);
            bool sameItems = requestedItems == null || decision.Actions.Select(a => a.Source.Object)
                .SequenceEqual(requestedItems, System.Collections.Generic.ReferenceEqualityComparer.Instance);
            if (pending && (!sameButtons || !sameItems || requested != key || kind != decision.Kind))
            {
                // Another action or page won the race. A replacement request
                // gets a fresh budget and cannot consume the old worker's row.
                Discard();
            }
            if (!pending)
            {
                pending = true;
                kind = decision.Kind;
                requested = key;
                requestedButtons = (decision.Context as EventContext)?.Event.CurrentOptions.ToArray();
                if (kind is DecisionKind.CardReward or DecisionKind.Treasure)
                    requestedItems = decision.Actions.Select(a => a.Source.Object).ToArray();
                retry.Start(now);
                if (reload)
                {
                    reload = false;
                    loading = StartLoad();
                }
            }
            load = true;
            if (!loading.IsCompleted) return retry.Expired(now) && Timeout(now, true);
            var (actor, encoder) = loading.GetAwaiter().GetResult();
            load = false;
            if (inference != null)
            {
                if (!inference.IsCompleted) return retry.Expired(now) && Timeout(now, false);
                var result = inference.GetAwaiter().GetResult();
                int count = decision.Actions.Count;
                if (result.Length < count) throw new InvalidDataException("Incomplete policy output");
                // The actor pads the final action dimension to multiples of eight.
                if (result.Length > count) Array.Resize(ref result, count);
                Team.AdjustRewardScores(decision, result);
                row = Actor.Best(result);
                memory = speculative!;
                previous = joint ? -1 : row;
                scores = result;
                failures = 0;
                Finish();
                return true;
            }
            if (sequence == 0) Entry.Info($"SpireNet ready: {role}");
            decision.Episode = episode;
            SpireAdvisor.Game.WinHistory.Fill(episode.Run, episode.Counters);
            var local = LocalContext.NetId;
            try
            {
                episode.HideRouteVotes = decision.Kind == DecisionKind.Map ||
                    decision.Context is EventContext { IsShared: true };
                using var guard = PreviewCloneGuard.Enter(decision);
                encoder.EncodeDecision(decision, 1, ++sequence, 0);
            }
            finally
            {
                episode.HideRouteVotes = false;
                LocalContext.NetId = local;
            }
            var bytes = encoder.Payload.ToArray();
            int seq = sequence, prev = previous;
            var token = lifetime.Token;
            var localMemory = speculative = memory.Fork();
            retry.BeginAttempt(now);
            inference = Task.Run(() => Predict(bytes, seq, prev, actor, localMemory, token), token);
            return false;
        }
        catch (TimeoutException) when (pending)
        {
            return Timeout(now, load);
        }
        catch (Exception ex)
        {
            Entry.Info("Using fallback: " + ex.Message);
            if (inference != null) AbandonWorker(false);
            Finish();
            previous = -1;
            if (loading.IsFaulted || ++failures >= 3) Dispose();
            return true;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        lifetime.Cancel();
        lifetime.Dispose();
        Observe(inference);
        Observe(loading);
        Finish();
    }
}
