using System;
using System.Collections.Generic;

// Pure: where a long tool is gripped, from its vertices in the model's own space.
// The long axis is the bounds' longest side; the head is the end whose last fifth is wider; the grip sits on the handle a
// tenth of the length from the narrow end, at the middle of the handle's cross-section there. Blade: from the handle line
// toward the head's farthest-reaching side, across the long axis.
internal static class GripMath
{
    internal const float MinRatio = 1.6f;

    internal struct Grip
    {
        public float[] At;     // the grip point
        public float[] Along;  // unit, from the grip toward the head
        public float[] Blade;  // unit, across Along, toward the side the head reaches out to
    }

    // The box along the model's own axes first (the axe and the sledgehammer are found this way). A tool lying tilted in
    // its model fails that box, so then the same is tried along the points' principal axes and turned back.
    internal static bool Find(IList<float[]> points, out Grip grip)
    {
        if (FindBox(points, out grip)) return true;
        float[][] axes;
        if (points == null || points.Count < 8 || !Principal(points, out axes)) return false;
        List<float[]> turned = new List<float[]>(points.Count);
        foreach (float[] p in points) turned.Add(new[] { Dot(p, axes[0]), Dot(p, axes[1]), Dot(p, axes[2]) });
        Grip g;
        if (!FindBox(turned, out g)) return false;
        grip = new Grip { At = Back(g.At, axes), Along = Back(g.Along, axes), Blade = Back(g.Blade, axes) };
        return true;
    }

    private static float Dot(float[] a, float[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }

    private static float[] Back(float[] v, float[][] axes)
    {
        float[] r = new float[3];
        for (int k = 0; k < 3; k++) r[k] = v[0] * axes[0][k] + v[1] * axes[1][k] + v[2] * axes[2][k];
        return r;
    }

    // Three orthonormal axes, the first along the points' greatest spread, the second along the greatest spread across it.
    private static bool Principal(IList<float[]> points, out float[][] axes)
    {
        axes = null;
        double[] mean = new double[3];
        foreach (float[] p in points) for (int k = 0; k < 3; k++) mean[k] += p[k];
        for (int k = 0; k < 3; k++) mean[k] /= points.Count;
        double[,] c = new double[3, 3];
        foreach (float[] p in points)
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++) c[i, j] += (p[i] - mean[i]) * (p[j] - mean[j]);
        double[] e1 = Dominant(c, null);
        if (e1 == null) return false;
        double[] e2 = Dominant(c, e1);
        if (e2 == null) return false;
        double[] e3 = { e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0] };
        axes = new[] { ToFloat(e1), ToFloat(e2), ToFloat(e3) };
        return true;
    }

    private static float[] ToFloat(double[] v) { return new[] { (float)v[0], (float)v[1], (float)v[2] }; }

    // Power iteration on the spread matrix, kept across `not` when given.
    private static double[] Dominant(double[,] c, double[] not)
    {
        double[] v = null;
        double best = -1;
        for (int s = 0; s < 3; s++)
        {
            double[] cand = { c[0, s], c[1, s], c[2, s] };
            if (not != null) Remove(cand, not);
            double n = cand[0] * cand[0] + cand[1] * cand[1] + cand[2] * cand[2];
            if (n > best) { best = n; v = cand; }
        }
        for (int it = 0; it < 100; it++)
        {
            double len = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            if (len < 1e-12) return null;
            for (int k = 0; k < 3; k++) v[k] /= len;
            double[] w = new double[3];
            for (int i = 0; i < 3; i++) w[i] = c[i, 0] * v[0] + c[i, 1] * v[1] + c[i, 2] * v[2];
            if (not != null) Remove(w, not);
            v = w;
        }
        double l = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        if (l < 1e-12) return null;
        return new[] { v[0] / l, v[1] / l, v[2] / l };
    }

    private static void Remove(double[] v, double[] axis)
    {
        double d = v[0] * axis[0] + v[1] * axis[1] + v[2] * axis[2];
        for (int k = 0; k < 3; k++) v[k] -= d * axis[k];
    }

    private static bool FindBox(IList<float[]> points, out Grip grip)
    {
        grip = new Grip();
        if (points == null || points.Count < 8) return false;
        float[] mn = { float.MaxValue, float.MaxValue, float.MaxValue }, mx = { float.MinValue, float.MinValue, float.MinValue };
        foreach (float[] p in points)
            for (int k = 0; k < 3; k++) { mn[k] = Math.Min(mn[k], p[k]); mx[k] = Math.Max(mx[k], p[k]); }
        float[] ext = { mx[0] - mn[0], mx[1] - mn[1], mx[2] - mn[2] };
        int ax = ext[0] >= ext[1] && ext[0] >= ext[2] ? 0 : ext[1] >= ext[2] ? 1 : 2;
        int a = (ax + 1) % 3, b = (ax + 2) % 3;
        float len = ext[ax];
        if (len <= 1e-4f || len < MinRatio * Math.Max(ext[a], ext[b])) return false;
        float lowCut = mn[ax] + 0.2f * len, highCut = mx[ax] - 0.2f * len;
        Slice low = new Slice(), high = new Slice();
        foreach (float[] p in points)
        {
            if (p[ax] <= lowCut) low.Add(p[a], p[b]);
            if (p[ax] >= highCut) high.Add(p[a], p[b]);
        }
        if (low.N == 0 || high.N == 0) return false;
        bool headHigh = high.Width >= low.Width;
        Slice handle = headHigh ? low : high, head = headHigh ? high : low;
        float handleEnd = headHigh ? mn[ax] : mx[ax];
        float sign = headHigh ? 1f : -1f;
        float[] at = new float[3];
        at[ax] = handleEnd + sign * 0.1f * len;
        at[a] = handle.MidA;
        at[b] = handle.MidB;
        float[] along = new float[3];
        along[ax] = sign;
        // The blade: across the long axis, toward where the head reaches farthest from the handle line.
        float ra = Math.Abs(head.MaxA - handle.MidA) >= Math.Abs(head.MinA - handle.MidA) ? head.MaxA - handle.MidA : head.MinA - handle.MidA;
        float rb = Math.Abs(head.MaxB - handle.MidB) >= Math.Abs(head.MinB - handle.MidB) ? head.MaxB - handle.MidB : head.MinB - handle.MidB;
        float[] blade = new float[3];
        if (Math.Abs(ra) >= Math.Abs(rb)) blade[a] = ra >= 0 ? 1f : -1f;
        else blade[b] = rb >= 0 ? 1f : -1f;
        grip = new Grip { At = at, Along = along, Blade = blade };
        return true;
    }

    // Where a fist closes, in the hand bone's own space (its origin is the wrist), from where the index, middle and pinky
    // knuckles and the thumb root sit in that space: three quarters of the way from the wrist to the knuckles, pushed out
    // of the palm. The palm is the side the thumb root lies on, so the rule fits both hands however their bones are
    // mirrored. False when the knuckles do not span a hand (then FallbackPalm is used).
    internal const float PalmReach = 0.75f;
    internal const float PalmDepth = 0.02f;
    internal static readonly float[] FallbackPalm = { 0f, 0.075f, 0f };

    internal static bool Palm(float[] index, float[] middle, float[] pinky, float[] thumb, out float[] at)
    {
        at = null;
        if (index == null || pinky == null || thumb == null) return false;
        float[] k = middle == null
            ? new[] { (index[0] + pinky[0]) * 0.5f, (index[1] + pinky[1]) * 0.5f, (index[2] + pinky[2]) * 0.5f }
            : new[] { (index[0] + middle[0] + pinky[0]) / 3f, (index[1] + middle[1] + pinky[1]) / 3f, (index[2] + middle[2] + pinky[2]) / 3f };
        float[] fingers = Unit(k);
        float[] across = Unit(new[] { pinky[0] - index[0], pinky[1] - index[1], pinky[2] - index[2] });
        if (fingers == null || across == null) return false;
        float[] n = Unit(new[]
        {
            fingers[1] * across[2] - fingers[2] * across[1],
            fingers[2] * across[0] - fingers[0] * across[2],
            fingers[0] * across[1] - fingers[1] * across[0],
        });
        if (n == null) return false;
        float side = n[0] * thumb[0] + n[1] * thumb[1] + n[2] * thumb[2];
        if (Math.Abs(side) < 1e-4f) return false;
        if (side < 0f) n = new[] { -n[0], -n[1], -n[2] };
        at = new float[3];
        for (int i = 0; i < 3; i++) at[i] = k[i] * PalmReach + n[i] * PalmDepth;
        return true;
    }

    // The game's third-person models of some tools are wrong: the crowbar's shows an axe, the pickaxe's has no mesh. Their
    // first-person models hold the real one. Use the first-person meshes when the third-person model has none, or none
    // of the meshes the first-person model shows.
    internal static bool UseFirstPerson(ICollection<string> third, ICollection<string> first)
    {
        if (first == null || first.Count == 0) return false;
        if (third == null || third.Count == 0) return true;
        foreach (string name in first) if (third.Contains(name)) return false;
        return true;
    }

    private static float[] Unit(float[] v)
    {
        float len = (float)Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        return len < 1e-6f ? null : new[] { v[0] / len, v[1] / len, v[2] / len };
    }

    private sealed class Slice
    {
        public int N;
        public float MinA = float.MaxValue, MaxA = float.MinValue, MinB = float.MaxValue, MaxB = float.MinValue;
        public void Add(float x, float y)
        {
            N++;
            MinA = Math.Min(MinA, x); MaxA = Math.Max(MaxA, x);
            MinB = Math.Min(MinB, y); MaxB = Math.Max(MaxB, y);
        }
        public float Width { get { return Math.Max(MaxA - MinA, MaxB - MinB); } }
        public float MidA { get { return (MinA + MaxA) * 0.5f; } }
        public float MidB { get { return (MinB + MaxB) * 0.5f; } }
    }
}
