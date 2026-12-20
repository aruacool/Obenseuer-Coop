using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WieldableItem;

// Carried lights: a lit flashlight in the hand or a lit headlamp shines from the player's figure on the others'
// games, aimed where the player looks. Off is off. (Lamps and switches in the world are DoorSync's.)
internal static class LightSync
{
    private const float CheckEvery = 0.25f;
    private const float Resend = 4f;
    private const float Stale = 12f;
    private const ulong MirrorId = 0;
    private static readonly FieldInfo onField = typeof(Flashlight).GetField("on", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly FieldInfo slotField = typeof(Flashlight).GetField("slotType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly Color Warm = new Color(1f, 0.95f, 0.86f);

    private sealed class Peer
    {
        public HeldWire.Beam Hand;
        public HeldWire.Beam Head;
        public int Pitch;
        public float At;
        public Light HandLight;
        public Light HeadLight;
    }

    private static readonly Dictionary<ulong, Peer> peers = new Dictionary<ulong, Peer>();
    private static float nextCheck;
    private static float sentAt;
    private static HeldWire.Beam sentHand;
    private static HeldWire.Beam sentHead;
    private static int sentPitch;
    private static bool logged;

    // ---- sending ----

    public static void Tick(float now, bool lobby)
    {
        try
        {
            Show();
            if (now < nextCheck) return;
            nextCheck = now + CheckEvery;
            HeldWire.Beam hand, head;
            Read(out hand, out head);
            int pitch = Pitch();
            if (Plugin.MirrorOn) Take(MirrorId, hand, head, pitch);
            if (!lobby) return;
            bool lit = hand != null || head != null;
            bool wasLit = sentHand != null || sentHead != null;
            bool changed = (hand == null) != (sentHand == null) || (head == null) != (sentHead == null)
                || (hand != null && !hand.Near(sentHand)) || (head != null && !head.Near(sentHead)) || (lit && Math.Abs(pitch - sentPitch) >= 4);
            if (!changed && (!lit || now - sentAt < Resend)) return;
            if (!lit && !wasLit && !changed) return;
            sentHand = hand;
            sentHead = head;
            sentPitch = pitch;
            sentAt = now;
            Session.SendAll(HeldSync.Channel, HeldWire.Lights(hand, head, pitch), changed);
            if (!logged && lit)
            {
                logged = true;
                CoopLog.Log.Info("lights: sending a lit " + (hand != null ? "flashlight" : "headlamp") + " to the others");
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("LightSync.Tick", e);
        }
    }

    // The local player's lit flashlights: only the local player has live Flashlight scripts (copies are stripped).
    private static void Read(out HeldWire.Beam hand, out HeldWire.Beam head)
    {
        hand = null;
        head = null;
        if (onField == null) return;
        foreach (Flashlight f in UnityEngine.Object.FindObjectsByType<Flashlight>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!(bool)onField.GetValue(f)) continue;
            Light l = null;
            if (f.lightList != null) foreach (Light x in f.lightList) if (x != null && x.enabled) { l = x; break; }
            HeldWire.Beam b = new HeldWire.Beam
            {
                Range = l != null ? Mathf.Clamp(l.range, 0.5f, 60f) : 6f,
                Angle = l != null && l.type == LightType.Spot ? Mathf.Clamp(l.spotAngle, 5f, 170f) : 70f,
                Intensity = l != null ? Mathf.Clamp(l.intensity, 0f, 20f) : 1.6f,
            };
            bool onHead = slotField != null && slotField.GetValue(f) != null && slotField.GetValue(f).ToString() == "Head";
            if (onHead) head = b;
            else hand = b;
        }
    }

    // Where this player looks: degrees, down is positive.
    internal static int Pitch()
    {
        Camera cam = Camera.main;
        if (cam == null) return 0;
        Vector3 f = cam.transform.forward;
        return Mathf.RoundToInt(-Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg);
    }

    // Which way on the compass this player looks, whatever way the body faces.
    internal static int Heading()
    {
        Camera cam = Camera.main;
        if (cam == null) return 0;
        Vector3 f = cam.transform.forward;
        // Straight up or down the top of the view tells it.
        if (new Vector2(f.x, f.z).sqrMagnitude < 0.0004f) f = cam.transform.up * (f.y > 0f ? -1f : 1f);
        return Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f)) % 360;
    }

    // ---- receiving ----

    public static void Handle(ulong from, HeldWire.Beam hand, HeldWire.Beam head, int pitch)
    {
        Take(from, hand, head, pitch);
    }

    private static void Take(ulong from, HeldWire.Beam hand, HeldWire.Beam head, int pitch)
    {
        Peer p;
        if (!peers.TryGetValue(from, out p)) peers[from] = p = new Peer();
        p.Hand = hand;
        p.Head = head;
        p.Pitch = pitch;
        p.At = Time.unscaledTime;
    }

    private static readonly List<ulong> gone = new List<ulong>();

    private static void Show()
    {
        if (peers.Count == 0) return;
        float now = Time.unscaledTime;
        gone.Clear();
        foreach (KeyValuePair<ulong, Peer> pair in peers)
        {
            Peer p = pair.Value;
            bool mirror = pair.Key == MirrorId && Plugin.MirrorOn;
            if (!mirror && !Session.Peers.Contains(pair.Key))
            {
                gone.Add(pair.Key);
                continue;
            }
            if (now - p.At > Stale) { p.Hand = null; p.Head = null; }
            Animator anim = Puppet.AnimOf(pair.Key);
            // The game holds a hand flashlight in the left (secondary) hand only.
            Transform hand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftHand) ?? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
            Transform head = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            Quaternion aim = anim == null ? Quaternion.identity : Quaternion.Euler(p.Pitch, anim.transform.eulerAngles.y + FigurePose.Turned(anim), 0f);
            Vector3 fwd = aim * Vector3.forward;
            Fit(ref p.HandLight, p.Hand, hand, hand == null ? Vector3.zero : hand.position + fwd * 0.12f, aim, "Coop flashlight");
            Fit(ref p.HeadLight, p.Head, head, head == null ? Vector3.zero : head.position + anim.transform.up * 0.13f + fwd * 0.12f, aim, "Coop headlamp");
        }
        foreach (ulong id in gone) Forget(id);
    }

    private static void Fit(ref Light light, HeldWire.Beam beam, Transform bone, Vector3 at, Quaternion aim, string name)
    {
        if (beam == null || bone == null)
        {
            if (light != null) UnityEngine.Object.Destroy(light.gameObject);
            light = null;
            return;
        }
        if (light == null)
        {
            GameObject go = new GameObject(name);
            light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = Warm;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.8f;
            light.renderMode = LightRenderMode.ForcePixel;
        }
        // Placed afresh every tick, so it may hang on a live parent when the puppet's bone is switched off.
        Transform hang = HeldSync.Live(bone);
        if (light.transform.parent != hang) light.transform.SetParent(hang, true);
        light.transform.position = at;
        light.transform.rotation = aim;
        light.range = beam.Range;
        light.spotAngle = beam.Angle;
        light.intensity = beam.Intensity;
    }

    public static void Forget(ulong id)
    {
        Peer p;
        if (!peers.TryGetValue(id, out p)) return;
        if (p.HandLight != null) UnityEngine.Object.Destroy(p.HandLight.gameObject);
        if (p.HeadLight != null) UnityEngine.Object.Destroy(p.HeadLight.gameObject);
        peers.Remove(id);
    }

    public static void Reset()
    {
        foreach (ulong id in new List<ulong>(peers.Keys)) Forget(id);
        sentHand = null;
        sentHead = null;
        sentAt = 0f;
        logged = false;
    }

    // Held copies of a flashlight must not shine on their own: their light is driven from here.
    public static bool IsFlashlight(GameObject wield)
    {
        return wield != null && wield.GetComponentInChildren<Flashlight>(true) != null;
    }
}
