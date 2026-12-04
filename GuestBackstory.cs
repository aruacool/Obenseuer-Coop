using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// A guest who joins on a fresh character (the host has no profile for them) starts with no addictions,
// because the player's data is removed from the host's world. Once that guest is in the world, this rolls
// a random new-game backstory from the game's own questions (StartSelection) and gives its addictions
// (see Backstory), then sends the profile to the host so a rejoin keeps them.
internal static class GuestBackstory
{
    private static readonly string[] AddictionFields = { "alcoholAddiction", "mushroomAddiction", "smokingAddiction", "gamblingAddiction" };
    private static readonly string[] StatFields = { "AlcoholAddiction", "MushroomAddiction", "SmokingAddiction", "GamblingAddiction" };
    private static readonly string[] Names = { "alcohol", "mushrooms", "smoking", "gambling" };
    private static bool due;

    public static void MarkFresh()
    {
        due = true;
    }

    public static void Clear()
    {
        due = false;
    }

    public static void ApplyIfDue()
    {
        if (!due) return;
        due = false;
        try
        {
            PlayerStats stats = PlayerStats.instance;
            object addictions = stats == null ? null : AccessTools.Field(typeof(PlayerStats), "addictions").GetValue(stats);
            if (addictions == null)
            {
                CoopLog.Log.Info("coop: backstory: no player stats yet, the fresh character keeps no addictions");
                return;
            }
            int found;
            List<BackstoryQuestion> questions = Questions(out found);
            bool off = StartingAddictionsOff();
            float[] total = Backstory.Roll(questions, off, n => UnityEngine.Random.Range(0, n));
            List<string> parts = new List<string>();
            for (int i = 0; i < Backstory.Kinds; i++)
            {
                if (total[i] <= 0f) continue;
                FieldInfo field = AccessTools.Field(addictions.GetType(), StatFields[i]);
                float now = (float)field.GetValue(addictions);
                field.SetValue(addictions, Math.Min(Backstory.Max, now + total[i]));
                parts.Add(Names[i] + " " + Mathf.RoundToInt(total[i]));
            }
            string what = parts.Count == 0 ? "no addictions" : string.Join(", ", parts.ToArray());
            CoopLog.Log.Info("coop: backstory: a fresh character got " + what + " from " + (found > 0 ? found + " backstory questions" : "the fallback, the backstory questions were not found") + (off ? ", the host's Starting Addictions is off" : ""));
            CoopNotice.Show("backstory", parts.Count == 0 ? "Your backstory left you without addictions" : "Your backstory: " + what + " addiction", 8f);
            GuestProfile.FlushNow("a fresh character got its backstory addictions");
        }
        catch (Exception e)
        {
            CoopLog.Once("GuestBackstory.Apply", e);
        }
    }

    private static bool StartingAddictionsOff()
    {
        try
        {
            object controller = AccessTools.Field(typeof(DifficultyController), "instance").GetValue(null);
            if (controller == null) return false;
            object info = AccessTools.Field(typeof(DifficultyController), "currentDifficultyInfo").GetValue(controller);
            if (info == null) return false;
            return (bool)AccessTools.Field(info.GetType(), "mandatoryStartingAddictionsDisabled").GetValue(info);
        }
        catch (Exception e)
        {
            CoopLog.Once("GuestBackstory.Difficulty", e);
            return false;
        }
    }

    // The game's backstory questions, if they are loaded on this machine.
    private static List<BackstoryQuestion> Questions(out int found)
    {
        List<BackstoryQuestion> questions = new List<BackstoryQuestion>();
        UnityEngine.Object[] assets = Resources.FindObjectsOfTypeAll(typeof(StartSelection));
        found = assets.Length;
        if (found == 0) return questions;
        Dictionary<UnityEngine.Object, int> index = new Dictionary<UnityEngine.Object, int>();
        for (int i = 0; i < assets.Length; i++) index[assets[i]] = i;
        FieldInfo selectionsField = AccessTools.Field(typeof(StartSelection), "selections");
        for (int i = 0; i < assets.Length; i++)
        {
            BackstoryQuestion question = new BackstoryQuestion();
            IList selections = selectionsField.GetValue(assets[i]) as IList;
            if (selections != null)
            {
                foreach (object selection in selections)
                {
                    if (selection == null) continue;
                    question.Answers.Add(AnswerOf(selection, index));
                }
            }
            questions.Add(question);
        }
        return questions;
    }

    private static BackstoryAnswer AnswerOf(object selection, Dictionary<UnityEngine.Object, int> index)
    {
        Type type = selection.GetType();
        BackstoryAnswer answer = new BackstoryAnswer();
        for (int k = 0; k < Backstory.Kinds; k++) answer.Addictions[k] = (int)AccessTools.Field(type, AddictionFields[k]).GetValue(selection);
        answer.Random = (int)AccessTools.Field(type, "randomAddiction").GetValue(selection);
        answer.CanBeDisabled = (bool)AccessTools.Field(type, "effectsCanBeDisabled").GetValue(selection);
        UnityEngine.Object next = AccessTools.Field(type, "nextSelection").GetValue(selection) as UnityEngine.Object;
        int at;
        if (next != null && index.TryGetValue(next, out at)) answer.Next = at;
        return answer;
    }
}
