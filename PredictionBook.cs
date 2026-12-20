using System.Collections.Generic;

internal enum PredictionOutcome { None, Confirmed, Corrected, RolledBack }

internal sealed class Settled
{
    public string Key;
    public string Snapshot;
    public string Predicted;
    public PredictionOutcome Outcome;
}

// Settlement rules for presses a guest ran on its own game before the area authority answered. One open prediction
// per interactable key. The authority's state (IS) corrects it, a reject (IREJ) or silence rolls it back, and an ack
// (IOK) followed by a quiet grace confirms it. No Unity types: the glue lives in InteractableSync.Predict.cs.
internal sealed class PredictionBook
{
    public const float OkGrace = 3f;
    public const float Timeout = 10f;

    private sealed class Entry
    {
        public string Snapshot;
        public string Predicted;
        public float OpenedAt;
        public float AckedAt = -1f;
    }

    private readonly Dictionary<string, Entry> open = new Dictionary<string, Entry>();

    public bool Open(string key, string snapshot, string predicted, float now)
    {
        if (key == null || open.ContainsKey(key)) return false;
        Entry e = new Entry();
        e.Snapshot = snapshot;
        e.Predicted = predicted;
        e.OpenedAt = now;
        open[key] = e;
        return true;
    }

    public bool IsOpen(string key)
    {
        return key != null && open.ContainsKey(key);
    }

    // Some presses (a Button) take effect a frame or a press delay later: the state they end in is filled in then.
    public bool SetPredicted(string key, string predicted)
    {
        Entry e;
        if (key == null || !open.TryGetValue(key, out e)) return false;
        e.Predicted = predicted;
        return true;
    }

    public PredictionOutcome OnOk(string key, float now)
    {
        Entry e;
        if (key != null && open.TryGetValue(key, out e) && e.AckedAt < 0f) e.AckedAt = now;
        return PredictionOutcome.None;
    }

    public PredictionOutcome OnState(string key)
    {
        if (key == null || !open.Remove(key)) return PredictionOutcome.None;
        return PredictionOutcome.Corrected;
    }

    public PredictionOutcome OnReject(string key, out string snapshot)
    {
        Settled done;
        PredictionOutcome outcome = OnReject(key, out done);
        snapshot = done == null ? null : done.Snapshot;
        return outcome;
    }

    public PredictionOutcome OnReject(string key, out Settled done)
    {
        done = Take(key, PredictionOutcome.RolledBack);
        return done == null ? PredictionOutcome.None : PredictionOutcome.RolledBack;
    }

    public List<Settled> Tick(float now)
    {
        List<Settled> done = new List<Settled>();
        List<string> keys = null;
        foreach (KeyValuePair<string, Entry> p in open)
        {
            Entry e = p.Value;
            bool confirmed = e.AckedAt >= 0f && now - e.AckedAt > OkGrace;
            bool silent = e.AckedAt < 0f && now - e.OpenedAt > Timeout;
            if (!confirmed && !silent) continue;
            if (keys == null) keys = new List<string>();
            keys.Add(p.Key);
        }
        if (keys == null) return done;
        foreach (string key in keys)
        {
            bool acked = open[key].AckedAt >= 0f;
            done.Add(Take(key, acked ? PredictionOutcome.Confirmed : PredictionOutcome.RolledBack));
        }
        return done;
    }

    public List<Settled> RollBackAll()
    {
        List<Settled> done = new List<Settled>();
        foreach (string key in new List<string>(open.Keys)) done.Add(Take(key, PredictionOutcome.RolledBack));
        return done;
    }

    public void Clear()
    {
        open.Clear();
    }

    // A rollback restores the snapshot only while the target still shows what this game predicted. If something else
    // (the button's own unpress timer, the authority's push) already changed it, that newer state stands.
    public static bool ShouldRestore(string currentState, string predicted)
    {
        return currentState == predicted;
    }

    private Settled Take(string key, PredictionOutcome outcome)
    {
        Entry e;
        if (key == null || !open.TryGetValue(key, out e)) return null;
        open.Remove(key);
        Settled s = new Settled();
        s.Key = key;
        s.Snapshot = e.Snapshot;
        s.Predicted = e.Predicted;
        s.Outcome = outcome;
        return s;
    }
}
