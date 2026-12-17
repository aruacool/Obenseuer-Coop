using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

// The floodgates under the tenement. Their buttons are shared ones, which the area's authority presses for everyone, but
// a gate itself (which way it runs, its lamps, its power, a fault) was known to the authority alone: a guest pressed and
// saw nothing happen. The authority now tells how its gates stand, and the others run theirs the same way.
//   <area>|FG|<guid>:<state>,...
internal static class FloodGates
{
    private const int Open = 1, Closed = 2, Fault = 4, NoPower = 8;
    private const float Every = 0.25f;
    private const float Repeat = 5f;
    private static readonly Dictionary<string, FloodGateControl> gates = new Dictionary<string, FloodGateControl>();
    private static readonly HashSet<FloodGateControl> breaks = new HashSet<FloodGateControl>();
    private static readonly MethodInfo stop = AccessTools.Method(typeof(FloodGateControl), "StopCoroutines");
    private static int scene = int.MinValue;
    private static float next, nextRepeat;
    private static string sent = "";

    private static bool Get(FloodGateControl gate, string field)
    {
        return (bool)AccessTools.Field(typeof(FloodGateControl), field).GetValue(gate);
    }

    private static void Set(FloodGateControl gate, string field, bool value)
    {
        AccessTools.Field(typeof(FloodGateControl), field).SetValue(gate, value);
    }

    internal static int State(FloodGateControl gate)
    {
        return (Get(gate, "open") ? Open : 0) | (Get(gate, "closed") ? Closed : 0) | (Get(gate, "alert") ? Fault : 0) | (Get(gate, "powerOff") ? NoPower : 0);
    }

    internal static void Tick(float now)
    {
        if (now < next || SaveController.Loading) return;
        next = now + Every;
        try
        {
            Index();
            if (gates.Count == 0) return;
            bool mine = FreeRoam.IAmAuthority;
            // A gate that can break at random breaks where the authority's does.
            foreach (FloodGateControl gate in breaks) if (gate != null) Set(gate, "randomBreak", mine);
            if (!mine) return;
            StringBuilder text = new StringBuilder();
            foreach (KeyValuePair<string, FloodGateControl> pair in gates)
            {
                if (pair.Value == null) continue;
                if (text.Length > 0) text.Append(',');
                text.Append(pair.Key).Append(':').Append(State(pair.Value));
            }
            string state = text.ToString();
            if (state == sent && now < nextRepeat) return;
            if (state != sent) CoopLog.Log.Info("coop: the floodgates changed, telling the area");
            sent = state;
            nextRepeat = now + Repeat;
            string here = GameRefs.AreaId;
            if (here == null) return;
            foreach (ulong peer in Session.PeersInArea(here)) Session.Send(peer, InteractableSync.Channel, here + "|FG|" + state + "|1", true);
        }
        catch (Exception e)
        {
            CoopLog.Once("FloodGates.Tick", e);
        }
    }

    internal static void Reset()
    {
        foreach (FloodGateControl gate in breaks) if (gate != null) Set(gate, "randomBreak", true);
        gates.Clear();
        breaks.Clear();
        scene = int.MinValue;
        sent = "";
    }

    private static void Index()
    {
        int handle = SceneManager.GetActiveScene().handle;
        if (handle == scene) return;
        gates.Clear();
        breaks.Clear();
        scene = handle;
        sent = "";
        foreach (FloodGateControl gate in UnityEngine.Object.FindObjectsByType<FloodGateControl>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (string.IsNullOrEmpty(gate.GUID)) continue;
            gates[gate.GUID] = gate;
            if (Get(gate, "randomBreak")) breaks.Add(gate);
        }
        if (gates.Count > 0) CoopLog.Log.Info("coop: " + gates.Count + " floodgates are shared here");
    }

    // From the authority of this area.
    internal static void Handle(string text)
    {
        if (SaveController.Loading) return;
        Index();
        foreach (string part in text.Split(new[] { ',' }))
        {
            int at = part.LastIndexOf(':'), want;
            FloodGateControl gate;
            if (at <= 0 || !int.TryParse(part.Substring(at + 1), out want) || want < 0 || want > 15) continue;
            if (!gates.TryGetValue(part.Substring(0, at), out gate) || gate == null || !gate.isActiveAndEnabled) continue;
            int have = State(gate);
            if (have == want) continue;
            Run(gate, have, want);
            CoopLog.Log.Info("coop: " + gate.name + " follows the host: " + have + " -> " + want);
        }
    }

    private static void Run(FloodGateControl gate, int have, int want)
    {
        bool moves = ((want & Open) != 0 && (have & Open) == 0) || ((want & Closed) != 0 && (have & Closed) == 0);
        bool cleared = (have & Fault) != 0 && (want & Fault) == 0;
        bool dark = (want & NoPower) != 0;
        if (moves || cleared)
        {
            // The authority's gate already went: whatever would hold this one back does not count.
            stop.Invoke(gate, null);
            Set(gate, "alert", false);
            Set(gate, "isBlinking", false);
            Set(gate, "powerOff", false);
        }
        if (moves && (want & Open) != 0) gate.OpenFloodGate();
        else if (moves) gate.CloseFloodGate();
        bool powered = (have & NoPower) == 0 || moves || cleared;
        if (dark && (powered || moves)) gate.TurnOff();
        else if (!dark && (!powered || cleared) && !moves) gate.TurnOn();
        if ((want & Fault) != 0 && (have & Fault) == 0 && !dark) gate.StartShowAlertLight();
        else if ((want & Fault) != 0) Set(gate, "alert", true);
    }
}
