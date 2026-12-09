using System.Collections.Generic;

// Decides which local light switches are worth sending. A light whose state did not change, a light that a peer
// just switched (the local game switching it back is its own automatic logic, not a player), and a light that keeps
// flipping (a sensor or a fight between two games) stay local, so two games never toss a light back and forth.
internal sealed class LightDamper
{
    public const int MaxSends = 6;
    public const float Window = 10f;
    public const float EchoQuiet = 1.5f;

    private readonly Dictionary<string, float> quietUntil = new Dictionary<string, float>();
    private readonly Dictionary<string, List<float>> sends = new Dictionary<string, List<float>>();
    private readonly HashSet<string> muted = new HashSet<string>();

    public bool ShouldSend(string key, float now, bool wasOn, bool isOn)
    {
        if (key == null || wasOn == isOn || muted.Contains(key)) return false;
        float until;
        if (quietUntil.TryGetValue(key, out until) && now < until) return false;
        List<float> times;
        if (!sends.TryGetValue(key, out times)) sends[key] = times = new List<float>();
        times.RemoveAll(t => now - t > Window);
        if (times.Count >= MaxSends)
        {
            muted.Add(key);
            return false;
        }
        times.Add(now);
        return true;
    }

    public void NoteRemote(string key, float now)
    {
        if (key != null) quietUntil[key] = now + EchoQuiet;
    }

    public bool Muted(string key)
    {
        return key != null && muted.Contains(key);
    }

    public void Reset()
    {
        quietUntil.Clear();
        sends.Clear();
        muted.Clear();
    }
}
