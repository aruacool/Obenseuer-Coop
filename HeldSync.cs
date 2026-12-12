using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using OS.Items;
using UnityEngine;
using WieldableItem;

// Other players see what you hold: the item's own third-person model, with its scripts, physics and sounds removed,
// sits in the same hand of your figure. A guitar's strums and held notes play from your figure on their games, using
// their own copy of the guitar's sounds.
internal static class HeldSync
{
    public const string Channel = "held";
    private const float CheckEvery = 0.25f;
    private const float Resend = 5f;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private sealed class Snd
    {
        public AudioClip Clip;
        public UnityEngine.Audio.AudioMixerGroup Mixer;
        public float Volume = 1f;
        public float Min = 1f;
        public float Max = 25f;
    }

    private sealed class Kit
    {
        public GameObject Model;
        public readonly Dictionary<string, Snd> Sounds = new Dictionary<string, Snd>();
    }

    private sealed class Peer
    {
        public HeldWire.Hand Right = new HeldWire.Hand();
        public HeldWire.Hand Left = new HeldWire.Hand();
        public GameObject RightObj;
        public GameObject LeftObj;
        public HeldWire.Hand RightBuilt;
        public HeldWire.Hand LeftBuilt;
        public AudioSource Source;
    }

    private static readonly Dictionary<ulong, Peer> peers = new Dictionary<ulong, Peer>();
    private static readonly Dictionary<int, Kit> kits = new Dictionary<int, Kit>();
    private static GameObject holder;
    private static HeldWire.Hand sentRight;
    private static HeldWire.Hand sentLeft;
    private static float nextCheck;
    private static float sentAt;
    private static bool guitarUse;
    private static readonly HashSet<int> described = new HashSet<int>();
    private static readonly HashSet<string> noted = new HashSet<string>();
    internal const string Auto = "*";
    private static bool installed;

    public static void Install()
    {
        if (installed) return;
        installed = true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".held");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(WieldableGuitar), "onPrimaryHold"), postfix: new HarmonyMethod(typeof(HeldSync), "HoldPostfix"));
            harmony.Patch(AccessTools.Method(typeof(WieldableGuitar), "onPrimaryStopHold"), postfix: new HarmonyMethod(typeof(HeldSync), "StopPostfix"));
            harmony.Patch(AccessTools.Method(typeof(WieldableGuitar), "onPrimaryUse"), prefix: new HarmonyMethod(typeof(HeldSync), "UsePrefix"), finalizer: new HarmonyMethod(typeof(HeldSync), "UseFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(WieldableGuitar), "onReloadUse"), prefix: new HarmonyMethod(typeof(HeldSync), "UsePrefix"), finalizer: new HarmonyMethod(typeof(HeldSync), "UseFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(RandomAudio), "PlayRandomClip", new[] { typeof(GameObject), typeof(bool), typeof(bool), typeof(float) }), postfix: new HarmonyMethod(typeof(HeldSync), "ClipPostfix"));
            CoopLog.Log.Info("coop: held item and guitar sync installed");
        }
        catch (Exception e)
        {
            CoopLog.Once("HeldSync.Install", e);
            harmony.UnpatchSelf();
        }
    }

    // ---- sending ----

    public static void Tick()
    {
        try
        {
            float now = Time.unscaledTime;
            if (!Session.IsInLobby)
            {
                if (peers.Count > 0) Reset();
                return;
            }
            Show();
            if (now < nextCheck) return;
            nextCheck = now + CheckEvery;
            HeldWire.Hand right = Read(true);
            HeldWire.Hand left = Read(false);
            bool changed = !right.Same(sentRight) || !left.Same(sentLeft);
            if (!changed && now - sentAt < Resend) return;
            sentRight = right;
            sentLeft = left;
            sentAt = now;
            Session.SendAll(Channel, HeldWire.Held(right, left), changed);
        }
        catch (Exception e)
        {
            CoopLog.Once("HeldSync.Tick", e);
        }
    }

    private static HeldWire.Hand Read(bool rightHand)
    {
        HeldWire.Hand h = new HeldWire.Hand();
        PlayerHandItems items = PlayerHandItems.instance;
        Animator anim = GameRefs.LocalAnimator;
        GameObject rig = GameRefs.LocalRig;
        if (items == null || anim == null || rig == null) return h;
        PlayerHandItems.IPlayerHandItem item = rightHand ? items.righthandItem : items.lefthandItem;
        if (item == null || item.item == null || !item.equipped) return h;
        GameObject model = item.objectThirdPerson;
        h.ItemId = item.item.ID;
        h.Bone = Auto;
        if (model == null) return h;
        Transform t = model.transform;
        Transform bone = anim.isHuman ? anim.GetBoneTransform(rightHand ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand) : null;
        float near = bone == null ? -1f : Vector3.Distance(Center(model, t.position), bone.position);
        Describe(h.ItemId, model, rig.transform, near);
        // Only a model that is visibly in the hand (third person) tells us the grip; otherwise the others centre it.
        if (bone == null || !model.activeInHierarchy || near < 0f || near > 0.6f) return h;
        if (t.parent != null && t.IsChildOf(rig.transform))
        {
            h.Bone = t.parent.name;
            Put(h, t.localPosition, t.localRotation, t.localScale);
            return h;
        }
        h.Bone = "";
        Vector3 ls = bone.lossyScale;
        Vector3 ms = t.lossyScale;
        Put(h, bone.InverseTransformPoint(t.position), Quaternion.Inverse(bone.rotation) * t.rotation,
            new Vector3(ms.x / Mathf.Max(ls.x, 1e-4f), ms.y / Mathf.Max(ls.y, 1e-4f), ms.z / Mathf.Max(ls.z, 1e-4f)));
        return h;
    }

    private static Vector3 Center(GameObject root, Vector3 fallback)
    {
        bool any = false;
        Bounds b = new Bounds(fallback, Vector3.zero);
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any ? b.center : fallback;
    }

    private static void Describe(int itemId, GameObject model, Transform rig, float near)
    {
        if (!described.Add(itemId)) return;
        string path = model.name;
        for (Transform p = model.transform.parent; p != null && path.Length < 300; p = p.parent) path = p.name + "/" + path;
        HashSet<string> kinds = new HashSet<string>();
        foreach (Component c in model.GetComponentsInChildren<Component>(true)) if (c != null) kinds.Add(c.GetType().Name);
        string[] k = new string[kinds.Count];
        kinds.CopyTo(k);
        CoopLog.Log.Info("held: item " + itemId + " third-person model " + path + " active " + model.activeInHierarchy + ", in rig " + model.transform.IsChildOf(rig)
            + ", " + (near < 0f ? "no hand bone" : near.ToString("0.00") + " m from the hand") + ", parts: " + string.Join(",", k));
    }

    private static void Put(HeldWire.Hand h, Vector3 p, Quaternion q, Vector3 s)
    {
        h.Pos[0] = p.x; h.Pos[1] = p.y; h.Pos[2] = p.z;
        h.Rot[0] = q.x; h.Rot[1] = q.y; h.Rot[2] = q.z; h.Rot[3] = q.w;
        h.Scale[0] = s.x; h.Scale[1] = s.y; h.Scale[2] = s.z;
    }

    private static int GuitarItem(WieldableGuitar g)
    {
        PlayerHandItems items = PlayerHandItems.instance;
        if (items == null || g == null) return -1;
        foreach (PlayerHandItems.IPlayerHandItem h in new[] { items.righthandItem, items.lefthandItem })
        {
            if (h != null && h.item != null && (object)h == (object)g) return h.item.ID;
        }
        return -1;
    }

    public static void HoldPostfix(WieldableGuitar __instance, AudioSource ___audioSource)
    {
        try
        {
            if (!Session.IsInLobby || ___audioSource == null || ___audioSource.clip == null || !___audioSource.isPlaying) return;
            int id = GuitarItem(__instance);
            if (id < 0) return;
            Session.SendAll(Channel, HeldWire.Sound(id, "hold", ___audioSource.clip.name), true);
            Note("sendhold." + id, "held: sending guitar notes of item " + id + " (" + ___audioSource.clip.name + ")");
        }
        catch (Exception e)
        {
            CoopLog.Once("HeldSync.Hold", e);
        }
    }

    public static void StopPostfix(WieldableGuitar __instance)
    {
        try
        {
            if (!Session.IsInLobby) return;
            int id = GuitarItem(__instance);
            if (id >= 0) Session.SendAll(Channel, HeldWire.Sound(id, "stop", ""), true);
        }
        catch (Exception e)
        {
            CoopLog.Once("HeldSync.Stop", e);
        }
    }

    public static void UsePrefix(WieldableGuitar __instance)
    {
        guitarUse = Session.IsInLobby && GuitarItem(__instance) >= 0;
        if (guitarUse) usingItem = GuitarItem(__instance);
    }

    private static int usingItem = -1;

    public static Exception UseFinalizer(Exception __exception)
    {
        guitarUse = false;
        usingItem = -1;
        return __exception;
    }

    public static void ClipPostfix(AudioClip __result)
    {
        try
        {
            if (!guitarUse || __result == null || usingItem < 0) return;
            Session.SendAll(Channel, HeldWire.Sound(usingItem, "use", __result.name), true);
            Note("senduse." + usingItem, "held: sending guitar strums of item " + usingItem + " (" + __result.name + ")");
        }
        catch (Exception e)
        {
            CoopLog.Once("HeldSync.Clip", e);
        }
    }

    // ---- receiving ----

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Session.Peers.Contains(from) || from == Session.Me || text == null) return;
            Peer p;
            if (!peers.TryGetValue(from, out p)) peers[from] = p = new Peer();
            HeldWire.Hand right, left;
            if (HeldWire.ParseHeld(text, out right, out left))
            {
                p.Right = right;
                p.Left = left;
                return;
            }
            int itemId;
            string kind, clip;
            if (HeldWire.ParseSound(text, out itemId, out kind, out clip)) Play(from, p, itemId, kind, clip);
        }
        catch (Exception e)
        {
            CoopLog.Once("HeldSync.Handle", e);
        }
    }

    private static void Show()
    {
        List<ulong> gone = null;
        foreach (KeyValuePair<ulong, Peer> pair in peers)
        {
            if (!Session.Peers.Contains(pair.Key))
            {
                (gone ?? (gone = new List<ulong>())).Add(pair.Key);
                continue;
            }
            Animator anim = Puppet.AnimOf(pair.Key);
            Peer p = pair.Value;
            Fit(anim, p.Right, ref p.RightObj, ref p.RightBuilt, true);
            Fit(anim, p.Left, ref p.LeftObj, ref p.LeftBuilt, false);
        }
        if (gone == null) return;
        foreach (ulong id in gone) Forget(id);
    }

    private static void Fit(Animator anim, HeldWire.Hand want, ref GameObject obj, ref HeldWire.Hand built, bool rightHand)
    {
        if (anim == null || want == null || want.Empty)
        {
            Drop(ref obj, ref built);
            return;
        }
        if (obj != null && built != null && built.Same(want)) return;
        Drop(ref obj, ref built);
        built = want;
        Kit kit = KitOf(want.ItemId);
        if (kit == null || kit.Model == null) return;
        bool auto = want.Bone == Auto;
        Transform bone = Bone(anim, auto ? "" : want.Bone, rightHand);
        if (bone == null)
        {
            Note("nobone." + want.ItemId, "held: no hand bone on the figure for item " + want.ItemId);
            return;
        }
        obj = UnityEngine.Object.Instantiate(kit.Model, bone);
        obj.name = "Coop held " + want.ItemId;
        if (auto)
        {
            obj.transform.localPosition = Vector3.zero;
            obj.transform.localRotation = Quaternion.identity;
            obj.transform.localScale = Vector3.one;
            Vector3 lossy = bone.lossyScale;
            if (lossy.x > 1e-4f) obj.transform.localScale = new Vector3(1f / lossy.x, 1f / lossy.y, 1f / lossy.z);
            obj.transform.position += bone.position - Center(obj, bone.position);
        }
        else
        {
            obj.transform.localPosition = new Vector3(want.Pos[0], want.Pos[1], want.Pos[2]);
            Quaternion q = new Quaternion(want.Rot[0], want.Rot[1], want.Rot[2], want.Rot[3]);
            obj.transform.localRotation = q.x == 0f && q.y == 0f && q.z == 0f && q.w == 0f ? Quaternion.identity : Quaternion.Normalize(q);
            obj.transform.localScale = new Vector3(want.Scale[0], want.Scale[1], want.Scale[2]);
        }
        int layer = BodyLayer(anim);
        Layer(obj.transform, layer);
        int shown = 0;
        foreach (Renderer r in obj.GetComponentsInChildren<Renderer>(true))
        {
            r.enabled = true;
            if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            shown++;
        }
        obj.SetActive(true);
        Note("fit." + want.ItemId, "held: showing item " + want.ItemId + " on bone " + bone.name + (auto ? " (centred)" : " (sender grip)") + ", layer " + layer + ", "
            + shown + " renderer(s), " + Vector3.Distance(Center(obj, bone.position), bone.position).ToString("0.00") + " m from the hand");
    }

    private static void Drop(ref GameObject obj, ref HeldWire.Hand built)
    {
        if (obj != null) UnityEngine.Object.Destroy(obj);
        obj = null;
        built = null;
    }

    private static Transform Bone(Animator anim, string name, bool rightHand)
    {
        if (!string.IsNullOrEmpty(name))
        {
            foreach (Transform t in anim.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }
        }
        return anim.isHuman ? anim.GetBoneTransform(rightHand ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand) : null;
    }

    private static int BodyLayer(Animator anim)
    {
        foreach (SkinnedMeshRenderer r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (r.enabled) return r.gameObject.layer;
        }
        return anim.gameObject.layer;
    }

    private static void Note(string key, string text)
    {
        if (noted.Count < 200 && noted.Add(key)) CoopLog.Log.Info(text);
    }

    private static void Layer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        for (int i = 0; i < t.childCount; i++) Layer(t.GetChild(i), layer);
    }

    private static void Play(ulong from, Peer p, int itemId, string kind, string clip)
    {
        Transform at = p.RightObj != null ? p.RightObj.transform : p.LeftObj != null ? p.LeftObj.transform : Puppet.ShellOf(from);
        if (at == null)
        {
            Note("nosrc." + from, "held: a guitar sound from " + Session.DisplayName(from) + " has nowhere to play (no figure here)");
            return;
        }
        if (p.Source == null || p.Source.transform.parent != at)
        {
            if (p.Source != null) UnityEngine.Object.Destroy(p.Source.gameObject);
            GameObject go = new GameObject("Coop held sound");
            go.transform.SetParent(at, false);
            p.Source = go.AddComponent<AudioSource>();
            p.Source.spatialBlend = 1f;
            p.Source.rolloffMode = AudioRolloffMode.Linear;
            p.Source.playOnAwake = false;
        }
        if (kind == "stop")
        {
            p.Source.Stop();
            return;
        }
        Kit kit = KitOf(itemId);
        Snd snd;
        if (kit == null || !kit.Sounds.TryGetValue(clip, out snd) || snd.Clip == null)
        {
            Note("noclip." + itemId + "." + clip, "held: item " + itemId + " has no sound named " + clip + " here (" + (kit == null ? 0 : kit.Sounds.Count) + " known)");
            return;
        }
        Note("play." + itemId, "held: playing guitar sounds of " + Session.DisplayName(from) + " (" + clip + ", distance " + snd.Min.ToString("0") + "-" + snd.Max.ToString("0") + " m)");
        p.Source.outputAudioMixerGroup = snd.Mixer;
        p.Source.minDistance = snd.Min;
        p.Source.maxDistance = Mathf.Max(snd.Max, snd.Min + 1f);
        if (kind == "use")
        {
            p.Source.PlayOneShot(snd.Clip, snd.Volume);
            return;
        }
        p.Source.clip = snd.Clip;
        p.Source.volume = snd.Volume;
        p.Source.Play();
    }

    // A stripped copy of the item's third-person model, and the sounds of its wield prefab by clip name.
    private static Kit KitOf(int itemId)
    {
        Kit kit;
        if (kits.TryGetValue(itemId, out kit)) return kit;
        kits[itemId] = kit = new Kit();
        try
        {
            Item item = ItemDatabase.instance == null ? null : ItemDatabase.instance.FetchItemByID(itemId);
            ItemEquipable eq = item == null ? null : item.GetActionOfType<ItemEquipable>() as ItemEquipable;
            if (eq == null) return kit;
            if (eq.wieldPrefab == null) eq.LoadPrefab();
            if (eq.wieldPrefab == null) return kit;
            if (holder == null)
            {
                holder = new GameObject("Coop held models");
                holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }
            // Under an inactive parent nothing of the prefab wakes up.
            GameObject wield = UnityEngine.Object.Instantiate(eq.wieldPrefab, holder.transform);
            try
            {
                PlayerHandItems.IPlayerHandItem hand = wield.GetComponent<PlayerHandItems.IPlayerHandItem>();
                GameObject third = hand == null ? null : hand.objectThirdPerson;
                if (third != null)
                {
                    kit.Model = UnityEngine.Object.Instantiate(third, holder.transform);
                    kit.Model.name = "Coop held model " + itemId;
                    Strip(kit.Model);
                    kit.Model.SetActive(true);
                }
                foreach (MonoBehaviour mb in wield.GetComponentsInChildren<MonoBehaviour>(true)) Sounds(mb, kit.Sounds, 0);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wield);
            }
            CoopLog.Log.Info("coop: held model for item " + itemId + (kit.Model != null ? " ready" : " not available (no third-person model)") + ", " + kit.Sounds.Count + " sound(s)");
        }
        catch (Exception e)
        {
            CoopLog.Once("HeldSync.Kit", e);
        }
        return kit;
    }

    private static void Strip(GameObject root)
    {
        foreach (Joint j in root.GetComponentsInChildren<Joint>(true)) UnityEngine.Object.DestroyImmediate(j);
        foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(mb);
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        foreach (Rigidbody r in root.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(r);
        foreach (AudioSource a in root.GetComponentsInChildren<AudioSource>(true)) UnityEngine.Object.DestroyImmediate(a);
        foreach (Animator a in root.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(a);
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.tag = "Untagged";
            t.gameObject.SetActive(true);
        }
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
    }

    private static void Sounds(object o, Dictionary<string, Snd> into, int depth)
    {
        if (o == null || depth > 2) return;
        foreach (FieldInfo f in o.GetType().GetFields(Fields))
        {
            object v;
            try { v = f.GetValue(o); }
            catch (Exception) { continue; }
            if (v == null) continue;
            RandomAudio ra = v as RandomAudio;
            if (ra != null)
            {
                if (ra.audioClips != null) foreach (AudioClip c in ra.audioClips) Add(into, c, ra.audioMixer, ra.volume, ra.minDistance, ra.maxDistance);
                continue;
            }
            SoundInfo si = v as SoundInfo;
            if (si != null)
            {
                Add(into, si.Clip, si.Mixer, si.SoundVolume, si.MinSoundDistance, si.SoundDistance);
                continue;
            }
            AudioClip clip = v as AudioClip;
            if (clip != null)
            {
                Add(into, clip, null, 1f, 1f, 25f);
                continue;
            }
            if (v is UnityEngine.Object || v is string || f.FieldType.IsPrimitive || f.FieldType.IsEnum) continue;
            IEnumerable list = v as IEnumerable;
            if (list != null)
            {
                foreach (object each in list)
                {
                    if (each is RandomAudio || each is SoundInfo) Sounds(new Box(each), into, depth + 1);
                }
            }
        }
    }

    private sealed class Box
    {
        public object Value;
        public Box(object v) { Value = v; }
    }

    private static void Add(Dictionary<string, Snd> into, AudioClip clip, UnityEngine.Audio.AudioMixerGroup mixer, float volume, float min, float max)
    {
        if (clip == null) return;
        string key = HeldWire.Clean(clip.name, HeldWire.MaxClip);
        if (into.ContainsKey(key)) return;
        into[key] = new Snd { Clip = clip, Mixer = mixer, Volume = volume <= 0f ? 1f : volume, Min = min <= 0f ? 1f : min, Max = max <= 0f ? 25f : max };
    }

    public static void Forget(ulong id)
    {
        Peer p;
        if (!peers.TryGetValue(id, out p)) return;
        peers.Remove(id);
        Drop(ref p.RightObj, ref p.RightBuilt);
        Drop(ref p.LeftObj, ref p.LeftBuilt);
        if (p.Source != null) UnityEngine.Object.Destroy(p.Source.gameObject);
    }

    public static void Reset()
    {
        foreach (ulong id in new List<ulong>(peers.Keys)) Forget(id);
        sentRight = null;
        sentLeft = null;
        sentAt = 0f;
        noted.Clear();
    }
}
