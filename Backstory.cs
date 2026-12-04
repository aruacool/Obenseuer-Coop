using System;
using System.Collections.Generic;

// One answer of a new-game backstory question (the game's StartSelection.Selection), only the parts a
// guest gets: alcohol, mushroom, smoking and gambling addiction, plus a random amount added to one of the
// four. Next is the index of the question this answer leads to, or -1.
internal sealed class BackstoryAnswer
{
    public readonly float[] Addictions = new float[4];
    public float Random;
    public bool CanBeDisabled;
    public int Next = -1;
}

internal sealed class BackstoryQuestion
{
    public readonly List<BackstoryAnswer> Answers = new List<BackstoryAnswer>();
}

// The addictions of a random backstory, the way StartSelection.Selection.AddStats adds them: each answer's
// fixed amounts, then its random amount to one addiction picked at random. An answer the game marks as
// removable gives nothing when the host's "Starting Addictions" difficulty is off. Money, items, people and
// furniture are not given: the group asked for addictions only, and people and furniture are host world state.
internal static class Backstory
{
    public const int Kinds = 4;
    public const float FallbackLevel = 40f;
    public const float Max = 100f;
    private const int MaxSteps = 64;

    // pick(n) returns a number from 0 to n-1. Returns alcohol, mushroom, smoking, gambling.
    public static float[] Roll(IList<BackstoryQuestion> questions, bool startingAddictionsOff, Func<int, int> pick)
    {
        float[] total = new float[Kinds];
        List<int> roots = Roots(questions);
        if (roots.Count == 0)
        {
            // The backstory questions were not found on this machine: one random addiction, like an answer's random part.
            if (!startingAddictionsOff) total[pick(Kinds)] = FallbackLevel;
            return total;
        }
        HashSet<int> seen = new HashSet<int>();
        int steps = 0;
        foreach (int root in roots)
        {
            int at = root;
            while (at >= 0 && at < questions.Count && seen.Add(at) && steps++ < MaxSteps)
            {
                List<BackstoryAnswer> answers = questions[at].Answers;
                if (answers.Count == 0) break;
                BackstoryAnswer chosen = answers[pick(answers.Count)];
                if (chosen == null) break;
                Add(total, chosen, startingAddictionsOff, pick);
                at = chosen.Next;
            }
        }
        for (int i = 0; i < Kinds; i++) total[i] = Math.Max(0f, Math.Min(Max, total[i]));
        return total;
    }

    private static void Add(float[] total, BackstoryAnswer answer, bool startingAddictionsOff, Func<int, int> pick)
    {
        if (answer.CanBeDisabled && startingAddictionsOff) return;
        for (int i = 0; i < Kinds; i++) total[i] += answer.Addictions[i];
        if (answer.Random != 0f) total[pick(Kinds)] += answer.Random;
    }

    // The questions no answer leads to: where a new game's backstory starts.
    private static List<int> Roots(IList<BackstoryQuestion> questions)
    {
        HashSet<int> led = new HashSet<int>();
        for (int i = 0; i < questions.Count; i++)
        {
            foreach (BackstoryAnswer a in questions[i].Answers)
            {
                if (a != null && a.Next >= 0 && a.Next != i) led.Add(a.Next);
            }
        }
        List<int> roots = new List<int>();
        for (int i = 0; i < questions.Count; i++)
        {
            if (!led.Contains(i)) roots.Add(i);
        }
        if (roots.Count == 0 && questions.Count > 0) roots.Add(0);
        return roots;
    }
}
