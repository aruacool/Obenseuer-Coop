using System;
using System.Collections.Generic;

// Pure: who lies where when several players share a bed, and how a bed's mattress is told from its other parts.
// Everyone in a bed lies on their left side in one row, close behind one another. The row is ordered by player id, so
// every machine lays the same people in the same places without asking anyone.
internal static class BedPlace
{
    internal const float Spacing = 0.24f;
    internal const float SameBed = 0.4f;

    // Metres from the middle of the bed towards the side the sleepers face.
    internal static float Offset(int index, int count)
    {
        return (index - (count - 1) / 2f) * Spacing;
    }

    internal static int Index(ulong me, IList<ulong> others)
    {
        int before = 0;
        for (int i = 0; i < others.Count; i++) if (others[i] < me) before++;
        return before;
    }

    // How sure it is that this mesh is what people lie on (0: not at all), how high above the mesh's lowest point they
    // lie (negative: on its top), and which end of its long axis the head goes to when there is no pillow of its own.
    internal static int Rank(string mesh, string part, out float top, out int head)
    {
        string m = (mesh ?? "").ToLowerInvariant(), p = (part ?? "").ToLowerInvariant();
        top = -1f;
        head = 1;
        if (IsPillow(m, p)) return 0;
        if (m.StartsWith("bed_003_reference", StringComparison.Ordinal)) { top = 0.56f; return 3; }
        if (m.StartsWith("bed_002_reference", StringComparison.Ordinal)) { top = 0.54f; return 3; }
        if (m.StartsWith("sleepingbag", StringComparison.Ordinal)) { top = 0.11f; head = -1; return 3; }
        if (m.StartsWith("hammock", StringComparison.Ordinal)) { top = 0.3f; return 3; }
        if (m.Contains("matress") || m.Contains("mattress") || p.Contains("matress") || p.Contains("mattress") || p.Contains("plane.006")) return 4;
        if (m.Contains("bedframe")) return 2;
        return m.StartsWith("bed", StringComparison.Ordinal) || p.StartsWith("bed", StringComparison.Ordinal) ? 1 : 0;
    }

    internal static bool IsPillow(string mesh, string part)
    {
        return (mesh ?? "").ToLowerInvariant().Contains("pillow") || (part ?? "").ToLowerInvariant().Contains("pillow");
    }
}
