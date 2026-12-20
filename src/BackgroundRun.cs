using System;
using UnityEngine;

// Keeps the game running while its window is not in front during a co-op session (see BackgroundPolicy).
internal static class BackgroundRun
{
    private static readonly BackgroundPolicy policy = new BackgroundPolicy();

    public static void Tick()
    {
        try
        {
            bool? value = policy.Next(Session.IsInLobby, Application.runInBackground);
            if (!value.HasValue) return;
            Application.runInBackground = value.Value;
            CoopLog.Log.Info(value.Value
                ? "coop: run in background turned on for the co-op session, so this game keeps talking to the others while its window is not in front"
                : "coop: run in background set back to off, the player's own setting, after the co-op session");
        }
        catch (Exception e)
        {
            CoopLog.Once("BackgroundRun.Tick", e);
        }
    }
}
