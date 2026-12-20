using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;
using UnityEngine.SceneManagement;

// Lamps and candles everyone in an area sees the same: the power button of placed furniture (lamps, and whatever
// else has one), multi-state lamps, candles and scripted light sets. A change goes through the area's authority
// like doors do; a player entering an area gets its current states from the authority. Lava and gradient lamps follow
// their furniture's power. Wall switches (LightTurnOffOn) stay with DoorSync.
internal static class LampSync
{
    public const string Channel = "lamp";
    private const float SceneGrace = 5f;
    private const float WelcomeDelay = 3f;
    private static readonly FieldInfo Burning = AccessTools.Field(typeof(CandleLight), "burning");
    private static readonly FieldInfo IsOn = AccessTools.Field(typeof(LightsON), "isOn");
    private static readonly LightDamper damper = new LightDamper();
    private static readonly Dictionary<string, Component> index = new Dictionary<string, Component>();
    private static readonly Dictionary<string, int> intent = new Dictionary<string, int>();
    private static readonly Dictionary<ulong, float> welcome = new Dictionary<ulong, float>();
    private static readonly HashSet<ulong> here = new HashSet<ulong>();
    private static readonly List<LampWire.Entry> parsed = new List<LampWire.Entry>();
    private static readonly Dictionary<ulong, float[]> rates = new Dictionary<ulong, float[]>();
    private static int sceneHandle = -1;
    private static int graceScene = int.MinValue;
    private static float graceAt;
    private static float nextForce;
    private static float nextWatch;
    private static int applying;

    public static void Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".lamp");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(Storage), "SetPowerSwitch", new[] { typeof(bool) }), prefix: new HarmonyMethod(typeof(LampSync), "PowerPrefix"), postfix: new HarmonyMethod(typeof(LampSync), "PowerPostfix"));
            harmony.Patch(AccessTools.Method(typeof(LightTurnOffOnMultiState), "SetState", new[] { typeof(int) }), prefix: new HarmonyMethod(typeof(LampSync), "StatePrefix"), postfix: new HarmonyMethod(typeof(LampSync), "StatePostfix"));
            harmony.Patch(AccessTools.Method(typeof(CandleLight), "Ignite"), prefix: new HarmonyMethod(typeof(LampSync), "CandlePrefix"), postfix: new HarmonyMethod(typeof(LampSync), "CandlePostfix"));
            harmony.Patch(AccessTools.Method(typeof(CandleLight), "Extinguish"), prefix: new HarmonyMethod(typeof(LampSync), "CandlePrefix"), postfix: new HarmonyMethod(typeof(LampSync), "CandlePostfix"));
            harmony.Patch(AccessTools.Method(typeof(LightsON), "TurnON"), postfix: new HarmonyMethod(typeof(LampSync), "SetOnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(LightsON), "TurnOFF"), postfix: new HarmonyMethod(typeof(LampSync), "SetOffPostfix"));
            CoopLog.Log.Info("coop: lamp, candle and furniture power sync installed");
        }
        catch (Exception e)
        {
            CoopLog.Once("LampSync.Install", e);
            harmony.UnpatchSelf();
        }
    }

    // ---- reading and applying each kind ----

    private static int Read(string kind, Component c)
    {
        switch (kind)
        {
            case "PW": return ((Storage)c).PowerSwitchedOn ? 1 : 0;
            case "MS": return Mathf.Clamp(((LightTurnOffOnMultiState)c).currentState, 0, LampWire.MaxState);
            case "CL": return Burning != null && (bool)Burning.GetValue(c) ? 1 : 0;
            case "LO": return IsOn != null && (bool)IsOn.GetValue(c) ? 1 : 0;
        }
        return 0;
    }

    private static void Apply(string kind, Component c, int state)
    {
        if (Read(kind, c) == state && kind != "LO") return;
        switch (kind)
        {
            case "PW": ((Storage)c).SetPowerSwitch(state == 1); break;
            case "MS":
                LightTurnOffOnMultiState m = (LightTurnOffOnMultiState)c;
                if (m.lightStates != null && state < m.lightStates.Count) m.SetState(state);
                break;
            case "CL": if (state == 1) ((CandleLight)c).Ignite(); else ((CandleLight)c).Extinguish(); break;
            case "LO":
                int was;
                if (intent.TryGetValue("LO:" + Key(c), out was) && was == state) return;
                if (state == 1) ((LightsON)c).TurnON(); else ((LightsON)c).TurnOFF();
                break;
        }
    }

    // ---- hooks ----

    public static void PowerPrefix(Storage __instance, out int __state) { __state = __instance != null ? Read("PW", __instance) : -1; }
    public static void PowerPostfix(Storage __instance, int __state) { Changed("PW", __instance, __state); }
    public static void StatePrefix(LightTurnOffOnMultiState __instance, out int __state) { __state = __instance != null ? Read("MS", __instance) : -1; }
    public static void StatePostfix(LightTurnOffOnMultiState __instance, int __state) { Changed("MS", __instance, __state); }
    public static void CandlePrefix(CandleLight __instance, out int __state) { __state = __instance != null ? Read("CL", __instance) : -1; }
    public static void CandlePostfix(CandleLight __instance, int __state) { Changed("CL", __instance, __state); }
    public static void SetOnPostfix(LightsON __instance) { Intent(__instance, 1); }
    public static void SetOffPostfix(LightsON __instance) { Intent(__instance, 0); }

    // A light set flickers through its own switching, so what is sent is what it was told to become.
    private static void Intent(LightsON l, int state)
    {
        try
        {
            if (l == null) return;
            string k = Key(l);
            if (k == null) return;
            int was;
            if (!intent.TryGetValue("LO:" + k, out was)) was = 1 - state;
            intent["LO:" + k] = state;
            Send("LO", k, was, state);
        }
        catch (Exception e)
        {
            CoopLog.Once("LampSync.Intent", e);
        }
    }

    private static void Changed(string kind, Component c, int was)
    {
        try
        {
            if (c == null || was < 0) return;
            int now = Read(kind, c);
            string k = Key(c);
            if (k != null) Send(kind, k, was, now);
        }
        catch (Exception e)
        {
            CoopLog.Once("LampSync.Changed", e);
        }
    }

    private static void Send(string kind, string key, int was, int now)
    {
        if (applying > 0 || was == now) return;
        if (!Session.IsInLobby || SaveData.Busy || GraceActive()) return;
        string area = GameRefs.AreaId;
        if (string.IsNullOrEmpty(area)) return;
        string dk = kind + ":" + key;
        bool wasMuted = damper.Muted(dk);
        if (!damper.ShouldSend(dk, Time.unscaledTime, false, true))
        {
            if (!wasMuted && damper.Muted(dk)) CoopLog.Log.Info("coop: lamp " + dk + " keeps switching by itself, it now stays local on each game");
            return;
        }
        Broadcast(LampWire.One(area, kind, key, now));
    }

    private static string Key(Component c)
    {
        MonoBehaviour m = c as MonoBehaviour;
        return m == null ? null : LampWire.SafeKey(CombatSync.KeyOf(m));
    }

    private static bool GraceActive()
    {
        int handle = SceneManager.GetActiveScene().handle;
        if (handle != graceScene)
        {
            graceScene = handle;
            graceAt = Time.unscaledTime;
            return true;
        }
        return Time.unscaledTime < graceAt + SceneGrace;
    }

    // ---- routing, as DoorSync: through the area's authority ----

    private static void Broadcast(string text)
    {
        try
        {
            string area = GameRefs.AreaId;
            ulong authority = FreeRoam.Authority;
            if (authority == 0UL || authority == Session.Me || Session.IsHost)
            {
                foreach (ulong p in Session.PeersInArea(area)) Session.Send(p, Channel, text, true);
                return;
            }
            if (Session.Peers.Contains(authority)) Session.Send(authority, Channel, text, true);
        }
        catch (Exception e)
        {
            CoopLog.Once("LampSync.Broadcast", e);
        }
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Session.Peers.Contains(from) || from == Session.Me) return;
            string area;
            bool batch;
            if (!LampWire.Parse(text, out area, out batch, parsed) || area != GameRefs.AreaId) return;
            string theirs = Session.AreaOf(from);
            if (!string.IsNullOrEmpty(theirs) && theirs != area) return;
            ulong authority = FreeRoam.Authority;
            // The same rule as doors: only the area's authority speaks for it, others reach it through the authority.
            if (authority == 0UL) return;
            if (batch && from != authority) return;
            if (!batch && from != authority && !FreeRoam.IAmAuthority) return;
            if (!batch && !Admit(from)) return;
            int done = 0;
            foreach (LampWire.Entry e in parsed) if (ApplyOne(e)) done++;
            if (batch && done > 0) CoopLog.Log.Info("coop: " + done + " lamp(s) set to the state of the authority of " + area);
            if (!batch && FreeRoam.IAmAuthority)
            {
                foreach (ulong p in Session.PeersInArea(area)) if (p != from) Session.Send(p, Channel, text, true);
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("LampSync.Handle", e);
        }
    }

    private static bool ApplyOne(LampWire.Entry e)
    {
        string dk = e.Kind + ":" + e.Key;
        Index(false);
        Component c;
        if (!index.TryGetValue(dk, out c) || c == null)
        {
            Index(true);
            if (!index.TryGetValue(dk, out c) || c == null) return false;
        }
        if (damper.Muted(dk)) return false;
        bool changed = Read(e.Kind, c) != e.State;
        damper.NoteRemote(dk, Time.unscaledTime);
        applying++;
        try
        {
            Apply(e.Kind, c, e.State);
            if (e.Kind == "LO") intent[dk] = e.State;
        }
        finally
        {
            applying--;
        }
        return changed;
    }

    private static bool Admit(ulong peer)
    {
        float now = Time.unscaledTime;
        float[] r;
        if (!rates.TryGetValue(peer, out r)) rates[peer] = r = new float[2];
        if (now - r[0] >= 1f) { r[0] = now; r[1] = 0f; }
        r[1] += 1f;
        return r[1] <= 30f;
    }

    // ---- the area's states for a newcomer ----

    public static void Tick()
    {
        try
        {
            if (!Session.IsInLobby || SaveData.Busy) return;
            float now = Time.unscaledTime;
            if (now < nextWatch) return;
            nextWatch = now + 1f;
            string area = GameRefs.AreaId;
            bool mine = FreeRoam.IAmAuthority;
            List<ulong> peers = area == null ? new List<ulong>() : Session.PeersInArea(area);
            foreach (ulong p in peers) if (!here.Contains(p) && mine && p != Session.Me) welcome[p] = now + WelcomeDelay;
            here.Clear();
            foreach (ulong p in peers) here.Add(p);
            if (!mine || welcome.Count == 0 || GraceActive()) return;
            List<ulong> due = new List<ulong>();
            foreach (KeyValuePair<ulong, float> w in welcome) if (now >= w.Value) due.Add(w.Key);
            if (due.Count == 0) return;
            Index(true);
            List<LampWire.Entry> all = new List<LampWire.Entry>();
            foreach (KeyValuePair<string, Component> pair in index)
            {
                if (pair.Value == null) continue;
                int colon = pair.Key.IndexOf(':');
                string kind = pair.Key.Substring(0, colon);
                int state = kind == "LO" && intent.ContainsKey(pair.Key) ? intent[pair.Key] : Read(kind, pair.Value);
                all.Add(new LampWire.Entry { Kind = kind, Key = pair.Key.Substring(colon + 1), State = state });
            }
            List<string> chunks = all.Count == 0 ? new List<string>() : LampWire.Batch(area, all);
            foreach (ulong p in due)
            {
                welcome.Remove(p);
                if (!here.Contains(p)) continue;
                foreach (string chunk in chunks) Session.Send(p, Channel, chunk, true);
                if (all.Count > 0) CoopLog.Log.Info("coop: sent " + all.Count + " lamp state(s) of " + area + " to " + Session.DisplayName(p));
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("LampSync.Tick", e);
        }
    }

    // ---- index ----

    private static void Index(bool force)
    {
        int handle = SceneManager.GetActiveScene().handle;
        float now = Time.unscaledTime;
        if (handle == sceneHandle && (!force || now < nextForce)) return;
        if (handle != sceneHandle)
        {
            damper.Reset();
            intent.Clear();
        }
        sceneHandle = handle;
        nextForce = now + 1f;
        index.Clear();
        HashSet<string> twice = new HashSet<string>();
        foreach (Storage s in UnityEngine.Object.FindObjectsByType<Storage>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (s != null && s.powerGridListener != null) Add("PW", s, twice);
        foreach (LightTurnOffOnMultiState m in UnityEngine.Object.FindObjectsByType<LightTurnOffOnMultiState>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Add("MS", m, twice);
        foreach (CandleLight c in UnityEngine.Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Add("CL", c, twice);
        foreach (LightsON l in UnityEngine.Object.FindObjectsByType<LightsON>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Add("LO", l, twice);
        foreach (string k in twice) index.Remove(k);
    }

    private static void Add(string kind, Component c, HashSet<string> twice)
    {
        if (c == null || c.gameObject.scene.name == "DontDestroyOnLoad" || !c.gameObject.scene.IsValid()) return;
        string k = Key(c);
        if (k == null) return;
        string dk = kind + ":" + k;
        if (index.ContainsKey(dk)) twice.Add(dk);
        else index[dk] = c;
    }

    public static void Reset()
    {
        index.Clear();
        intent.Clear();
        welcome.Clear();
        here.Clear();
        damper.Reset();
        sceneHandle = -1;
        graceScene = int.MinValue;
    }
}
