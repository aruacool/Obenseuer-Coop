using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;

// Broken walls, boards and glass (Breakable) and taken respawning map items (a fire axe on the wall, ...) used to
// change only on the game of the player who broke or took them. The area's authority, whose save keeps the area,
// never heard of it, so they came back. Now the change goes to the authority, which applies it the game's own way
// (a full break that fires the game's outputs; the game's own take, which starts its respawn timer) and passes it to
// everyone else in the area, who apply it quietly.
internal static class WorldBreak
{
    public const string Channel = "brk";
    private const int MaxText = 600;
    private const float IndexEvery = 2f;
    private static readonly Dictionary<string, Breakable> breakables = new Dictionary<string, Breakable>();
    // One pickup can pass here twice; a later one is a new pickup of the respawned item.
    private const float TakenAgain = 5f;
    private static readonly Dictionary<string, float> sentTaken = new Dictionary<string, float>();
    private static string indexedScene;
    private static float indexedAt = -100f;
    private static int applying;
    private static bool installed;

    public static void Install()
    {
        if (installed) return;
        installed = true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".break");
        try
        {
            System.Reflection.MethodBase brk = AccessTools.Method(typeof(Breakable), "Break");
            if (brk == null) throw new MissingMethodException("Breakable", "Break");
            harmony.Patch(brk, prefix: new HarmonyMethod(typeof(WorldBreak), "BreakPrefix"), postfix: new HarmonyMethod(typeof(WorldBreak), "BreakPostfix"));
            if (!Session.Register(Channel, Handle)) CoopLog.Log.Error("channel " + Channel + " is owned by another mod, wall and loot sync is off");
            CoopLog.Log.Info("coop: wall and loot sync installed");
        }
        catch (Exception e)
        {
            CoopLog.Once("WorldBreak.Install", e);
            harmony.UnpatchSelf();
        }
    }

    public static void BreakPrefix(Breakable __instance, out int __state)
    {
        __state = __instance == null ? 0 : __instance.strength;
    }

    // Break(int damage, Vector3 direction, Vector3 point, DamageType type, bool onLoadingGame, bool silent)
    public static void BreakPostfix(Breakable __instance, int __state, object[] __args)
    {
        try
        {
            if (applying > 0 || __instance == null || __state <= 0 || __instance.strength > 0) return;
            if (!Session.IsInLobby || __args == null || __args.Length < 6 || (bool)__args[4]) return;
            string guid = __instance.GUID;
            if (!WorldBreakWire.GuidOk(guid)) return;
            Vector3 d = (Vector3)__args[1];
            Vector3 p = (Vector3)__args[2];
            int type = Convert.ToInt32(__args[3]);
            Broadcast(WorldBreakWire.Break(GameRefs.AreaId, guid, (int)__args[0], type, new[] { d.x, d.y, d.z }, new[] { p.x, p.y, p.z }));
            CoopLog.Log.Info("coop: broke " + __instance.name + " (" + guid + "), telling the area");
        }
        catch (Exception e)
        {
            CoopLog.Once("WorldBreak.BreakPostfix", e);
        }
    }

    // Called once a pickup is allowed to go ahead on this game.
    public static void Picked(Collectible item)
    {
        Taken(item, false);
    }

    // Eaten or drunk where it lay.
    public static void UsedUp(Collectible item)
    {
        Taken(item, true);
    }

    private static void Taken(Collectible item, bool used)
    {
        try
        {
            if (applying > 0 || item == null || !Session.IsInLobby) return;
            if (!ItemHost.Respawns(item) || ItemHost.Spawned(item)) return;
            CollectibleItem piece = item as CollectibleItem;
            if (piece != null && (piece.spawner != null || (!used && !piece.InventoryIsNotFull()))) return;
            string guid = item.GUID;
            if (!WorldBreakWire.GuidOk(guid)) return;
            float now = Time.unscaledTime;
            float before;
            if (sentTaken.TryGetValue(guid, out before) && now - before < TakenAgain) return;
            sentTaken[guid] = now;
            Broadcast(WorldBreakWire.Taken(GameRefs.AreaId, guid));
            CoopLog.Log.Info("coop: took the respawning " + item.name + " (" + guid + "), telling the area");
        }
        catch (Exception e)
        {
            CoopLog.Once("WorldBreak.Picked", e);
        }
    }

    public static void Reset()
    {
        breakables.Clear();
        sentTaken.Clear();
        indexedScene = null;
        indexedAt = -100f;
    }

    private static void Broadcast(string text)
    {
        string here = GameRefs.AreaId;
        if (here == null || Encoding.UTF8.GetByteCount(text) > MaxText) return;
        ulong authority = FreeRoam.Authority;
        if (authority == 0UL || authority == Session.Me || Session.IsHost)
        {
            List<ulong> peers = Session.PeersInArea(here);
            for (int i = 0; i < peers.Count; i++) Session.Send(peers[i], Channel, text, true);
            return;
        }
        if (Session.Peers.Contains(authority)) Session.Send(authority, Channel, text, true);
    }

    private static void Relay(ulong from, string text)
    {
        if (!FreeRoam.IAmAuthority && !Session.IsHost) return;
        List<ulong> peers = Session.PeersInArea(GameRefs.AreaId);
        for (int i = 0; i < peers.Count; i++)
        {
            if (peers[i] != from) Session.Send(peers[i], Channel, text, true);
        }
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Session.Peers.Contains(from) || from == Session.Me || text == null || Encoding.UTF8.GetByteCount(text) > MaxText) return;
            string[] f = text.Split('|');
            if (f.Length < 3 || f[0] != GameRefs.AreaId) return;
            string area = Session.AreaOf(from);
            if (!string.IsNullOrEmpty(area) && area != f[0]) return;
            bool authority = FreeRoam.IAmAuthority || (FreeRoam.Authority == 0UL && Session.IsHost);
            int damage, type;
            float[] dir, point;
            bool applied;
            if (WorldBreakWire.ParseBreak(f, out damage, out type, out dir, out point)) applied = ApplyBreak(f[2], damage, type, dir, point, authority);
            else if (WorldBreakWire.ParseTaken(f)) applied = ApplyTaken(f[2], authority);
            else return;
            if (applied && authority) Relay(from, text);
        }
        catch (Exception e)
        {
            CoopLog.Once("WorldBreak.Handle", e);
        }
    }

    private static bool ApplyBreak(string guid, int damage, int type, float[] dir, float[] point, bool authority)
    {
        Breakable b = FindBreakable(guid);
        if (b == null || b.strength <= 0) return b != null;
        int hit = Math.Max(damage, b.strength);
        Vector3 d = new Vector3(dir[0], dir[1], dir[2]);
        Vector3 p = new Vector3(point[0], point[1], point[2]);
        applying++;
        try
        {
            // The authority breaks it for real (its outputs and its save); everyone else just shows it broken.
            Shared.Apply(() => b.Break(hit, d, p, (DamageReceiver.DamageType)type, !authority, false));
        }
        finally
        {
            applying--;
        }
        CoopLog.Log.Info("coop: " + b.name + " (" + guid + ") was broken by another player" + (authority ? ", kept in this area's save" : ""));
        return true;
    }

    private static bool ApplyTaken(string guid, bool authority)
    {
        Collectible found = null;
        foreach (Collectible c in Collectible.allCollectibles)
        {
            if (c != null && c.GUID == guid && c.gameObject.scene.isLoaded) { found = c; break; }
        }
        if (found == null) return false;
        Collider col = found.GetComponent<Collider>();
        if (!found.gameObject.activeInHierarchy || (col != null && !col.enabled)) return true;
        applying++;
        try
        {
            Collectible item = found;
            Shared.Apply(() => item.Destroy());
        }
        finally
        {
            applying--;
        }
        CoopLog.Log.Info("coop: " + found.name + " (" + guid + ") was taken by another player" + (authority ? ", kept in this area's save" : ""));
        return true;
    }

    private static Breakable FindBreakable(string guid)
    {
        Breakable b;
        string scene = GameRefs.AreaId;
        if (scene != indexedScene) breakables.Clear();
        if (breakables.TryGetValue(guid, out b) && b != null) return b;
        float now = Time.unscaledTime;
        if (scene == indexedScene && now - indexedAt < IndexEvery) return null;
        indexedScene = scene;
        indexedAt = now;
        breakables.Clear();
        foreach (Breakable each in UnityEngine.Object.FindObjectsByType<Breakable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (each != null && WorldBreakWire.GuidOk(each.GUID)) breakables[each.GUID] = each;
        }
        return breakables.TryGetValue(guid, out b) ? b : null;
    }
}
