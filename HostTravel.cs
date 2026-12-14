using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

internal static class HostTravel
{
    private static bool installed;
    public static bool Ready { get; private set; }

    public static void Install()
    {
        if (installed) return;
        installed = true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".travel");
        try
        {
            MethodInfo original = AccessTools.Method(typeof(SaveController), "ChangeLevel", new Type[] { typeof(string), typeof(string) }, null);
            if (original == null) throw new MissingMethodException(typeof(SaveController).Name, "ChangeLevel");
            HarmonyMethod prefix = new HarmonyMethod(typeof(HostTravel), "ChangeLevelPrefix");
            prefix.priority = (int)Priority.First;
            harmony.Patch(original, prefix: prefix);
            SaveController.LoadingDone += OnLoadingDone;
            CoopLog.Log.Info("coop: host travel hook installed on SaveController.ChangeLevel");
            Ready = true;
        }
        catch (Exception e)
        {
            CoopLog.Once("HostTravel.Install", e);
            harmony.UnpatchSelf();
        }
    }

    private static float soloUntil;
    private static string soloReason = "";

    public static void SoloTravelNext(string reason)
    {
        soloReason = reason;
        soloUntil = Time.realtimeSinceStartup + 30f;
        if (CoopDebug.On("death")) CoopDebug.Event("death", "solotravel", "the next host travel is the host's own (" + reason + "), armed for 30 s and the stale door probe is ignored in that window");
    }

    public static bool ChangeLevelPrefix(string newlevel, string newLevelEntrypoint)
    {
        try
        {
            if (!Session.IsHost) return true;
            if (string.IsNullOrEmpty(newlevel))
            {
                Solo.NoteTravel();
                return true;
            }
            string here = GameRefs.AreaId;
            if (here == null || string.Equals(here, newlevel, StringComparison.Ordinal))
            {
                soloUntil = 0f;
                Solo.NoteTravel();
                return true;
            }
            bool armed = Time.realtimeSinceStartup < soloUntil;
            bool probe = DoorTravel();
            bool door = armed ? false : probe;
            if (armed) CoopLog.Log.Info("death: host solo travel armed (" + soloReason + ")" + (probe ? ", ignored the stale door probe" : ""));
            if (door && !holdGo && ContainerHost.GuestHoldsAny())
            {
                GuestSaveHooks.ReleaseDoorLock();
                if (holdScene == null) HoldForContainers(here, newlevel, newLevelEntrypoint);
                else CoopNotice.Show("hold|container", "Waiting for the others to close their containers...", 3f);
                return false;
            }
            bool solo = armed;
            if (solo) soloUntil = 0f;
            bool go = FreeRoam.HostChangeLevel(newlevel, newLevelEntrypoint, solo, door);
            CoopLog.Log.Info("coop: host travel to " + newlevel + " from " + here + (solo ? " (" + soloReason + ")" : "") + (go ? "" : ", held for the guest's live copy"));
            if (go) Solo.NoteTravel();
            return go;
        }
        catch (Exception e)
        {
            Solo.NoteTravel();
            CoopLog.Once("HostTravel.ChangeLevelPrefix", e);
            return true;
        }
    }

    private static bool DoorTravel()
    {
        InteractObjects objects = InteractObjects.instance;
        if (objects == null) return false;
        return objects.lastUsedInteractable is Changelevel;
    }

    public static void GuestLoaded(ulong guest, string guestScene)
    {
        try
        {
            if (!Session.IsHost || guestScene == null || guestScene.Length == 0) return;
            string here = GameRefs.AreaId;
            if (here == null)
            {
                CoopLog.Log.Info("coop: guest " + guest + " loaded " + guestScene + " while the host is not in a world");
                return;
            }
            if (string.Equals(guestScene, here, StringComparison.Ordinal))
            {
                CoopLog.Log.Info("coop: guest " + guest + " loaded the host scene " + here);
                return;
            }
            CoopLog.Log.Info("coop: guest " + guest + " is in " + guestScene + ", the host is in " + here);
        }
        catch (Exception e)
        {
            CoopLog.Once("HostTravel.GuestLoaded", e);
        }
    }

    private const float ContainerWait = 4f;
    private const float CraftWait = 12f;
    private static string holdScene;
    private static string holdEntry;
    private static string holdFrom;
    private static float holdUntil;
    private static bool holdGo;

    // A guest with a container open used to stop the host at the door ("A guest is using a container") for as long
    // as it stayed open. Now the guests are asked to close it and the travel goes on once their contents landed, or
    // after a short wait; a lock still held then is released by the scene change and the guest's copy is put back.
    private static void HoldForContainers(string here, string scene, string entry)
    {
        bool craft;
        System.Collections.Generic.List<ulong> asked = ContainerHost.FlushGuests(out craft);
        holdScene = scene;
        holdEntry = entry;
        holdFrom = here;
        holdUntil = Time.realtimeSinceStartup + (craft ? CraftWait : ContainerWait);
        string names = "";
        for (int i = 0; i < asked.Count; i++) names += (i > 0 ? ", " : "") + Session.DisplayName(asked[i]);
        CoopNotice.Show("hold|container", asked.Count > 0 ? "Closing " + names + "'s container before you leave..." : "A guest's craft is finishing, leaving in a moment...", 4f);
        CoopLog.Log.Info("coop: host travel to " + scene + " waits for " + asked.Count + " guest container(s)" + (craft ? " and a guest craft" : ""));
    }

    public static void Tick()
    {
        try
        {
            if (holdScene == null) return;
            if (!Session.IsHost || !Session.IsInLobby || GameRefs.AreaId != holdFrom || SaveController.Loading)
            {
                holdScene = null;
                return;
            }
            bool clear = !ContainerHost.GuestHoldsAny();
            if (!clear && Time.realtimeSinceStartup < holdUntil) return;
            string scene = holdScene;
            string entry = holdEntry;
            holdScene = null;
            CoopLog.Log.Info("coop: host travel to " + scene + " goes on, " + (clear ? "the guest containers are closed" : "a guest container was still held, the scene change releases it"));
            holdGo = true;
            try { SaveController.ChangeLevel(scene, string.IsNullOrEmpty(entry) ? "NONE" : entry); }
            finally { holdGo = false; }
        }
        catch (Exception e)
        {
            holdScene = null;
            CoopLog.Once("HostTravel.Tick", e);
        }
    }

    private static void OnLoadingDone()
    {
        soloUntil = 0f;
        holdScene = null;
    }
}
