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
        public bool Guitar;
        public bool GripRead;
        public bool HasGrip;
        public Vector3 GripAt, GripAlong, GripBlade;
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
        // The figure strums until then: single notes have short gaps between them.
        public float PlaysUntil;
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
    internal const ulong MirrorId = 0;
    private const float PlayOn = 0.8f;
    private static float nextWatch;
    private static int watchLines;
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
            bool lobby = Session.IsInLobby;
            if (!lobby && !Plugin.MirrorOn)
            {
                if (peers.Count > 0) Reset();
                return;
            }
            Show();
            Watch(now);
            LightSync.Tick(now, lobby);
            if (now < nextCheck) return;
            nextCheck = now + CheckEvery;
            HeldWire.Hand right = Read(true);
            HeldWire.Hand left = Read(false);
            if (Plugin.MirrorOn)
            {
                // Solo test: the mirror puppet holds what you hold.
                Peer m;
                if (!peers.TryGetValue(MirrorId, out m)) peers[MirrorId] = m = new Peer();
                m.Right = right;
                m.Left = left;
            }
            if (!lobby) return;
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
        if (item == null) return h;
        string hand = rightHand ? "right" : "left";
        if (item.item == null)
        {
            Note("skip." + hand + ".noitem", "held: your " + hand + " hand holds a " + item.GetType().Name + " with no item, it is not shown");
            return h;
        }
        // Drawn: a tool sets equipped; a flashlight never does, its fullyEquipped is set while it is up and lit.
        if (!item.equipped && !item.fullyEquipped)
        {
            Note("skip." + hand + "." + item.item.ID, "held: your " + hand + " hand item " + item.item.ID + " (" + item.GetType().Name + ") is put away (equipped False, fully equipped False), it is not shown until drawn");
            return h;
        }
        GameObject model = item.objectThirdPerson;
        h.ItemId = item.item.ID;
        h.Bone = Auto;
        // The game never puts an item in the body's hand: its third-person model hangs 0.33 m under the head.
        // So no grip is sent and the others centre the model on the figure's hand.
        if (model == null) return h;
        Transform bone = anim.isHuman ? anim.GetBoneTransform(rightHand ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand) : null;
        float near = bone == null ? -1f : Vector3.Distance(Center(model, model.transform.position), bone.position);
        Describe(h.ItemId, model, rig.transform, near);
        return h;
    }

    // The grip of a long tool from its mesh, once per item, in the model root's own space (its scale cancels out).
    private static void ReadGrip(Kit kit, GameObject obj)
    {
        if (kit.GripRead) return;
        kit.GripRead = true;
        try
        {
            List<float[]> pts = new List<float[]>();
            Matrix4x4 toRoot = obj.transform.worldToLocalMatrix;
            foreach (MeshFilter mf in obj.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh m = mf.sharedMesh;
                if (m == null) continue;
                if (!m.isReadable)
                {
                    Note("grip.unreadable." + m.name, "held: the mesh " + m.name + " cannot be read, its item is held by the middle");
                    return;
                }
                Matrix4x4 to = toRoot * mf.transform.localToWorldMatrix;
                Vector3[] v = m.vertices;
                int step = Math.Max(1, v.Length / 4000);
                for (int i = 0; i < v.Length; i += step)
                {
                    Vector3 q = to.MultiplyPoint3x4(v[i]);
                    pts.Add(new[] { q.x, q.y, q.z });
                }
            }
            GripMath.Grip g;
            if (!GripMath.Find(pts, out g)) return;
            kit.HasGrip = true;
            kit.GripAt = new Vector3(g.At[0], g.At[1], g.At[2]);
            kit.GripAlong = new Vector3(g.Along[0], g.Along[1], g.Along[2]);
            kit.GripBlade = new Vector3(g.Blade[0], g.Blade[1], g.Blade[2]);
        }
        catch (Exception e)
        {
            CoopLog.Once("HeldSync.ReadGrip", e);
        }
    }

    // The middle of what a model draws, in world space. Plain meshes are measured from their own bounds, which also holds
    // while the model is switched off (it is placed under a switched-off bone).
    private static Vector3 Center(GameObject root, Vector3 fallback)
    {
        bool any = false;
        Bounds b = new Bounds(fallback, Vector3.zero);
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            MeshFilter mf = r is MeshRenderer ? r.GetComponent<MeshFilter>() : null;
            if (mf != null && mf.sharedMesh == null) continue;
            if (mf == null)
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
                continue;
            }
            Bounds m = mf.sharedMesh.bounds;
            Matrix4x4 to = mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = to.MultiplyPoint3x4(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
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
            // The game calls this every frame the button is held: send a note only when one starts (a new clip, or the
            // same clip from its beginning again), else every friend restarts it each frame and hears a stutter.
            string clip = ___audioSource.clip.name;
            float time = ___audioSource.time;
            bool fresh = clip != holdClip || time + 0.05f < holdTime;
            holdTime = time;
            if (!fresh) return;
            holdClip = clip;
            Session.SendAll(Channel, HeldWire.Sound(id, "hold", clip), true);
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
            holdClip = null;
            holdTime = 0f;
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
    private static string holdClip;
    private static float holdTime;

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
            HeldWire.Beam handBeam, headBeam;
            int pitch;
            if (HeldWire.ParseLights(text, out handBeam, out headBeam, out pitch))
            {
                LightSync.Handle(from, handBeam, headBeam, pitch);
                return;
            }
            if (HeldWire.ParseSmoke(text, out itemId))
            {
                Smoking.Remote(from, itemId);
                return;
            }
            if (SwingSync.Handle(from, text)) return;
            string emote;
            float into;
            if (EmoteWire.Parse(text, out emote, out into))
            {
                Emote.Handle(from, emote, into);
                return;
            }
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
            if (!Session.Peers.Contains(pair.Key) && !(pair.Key == MirrorId && Plugin.MirrorOn))
            {
                (gone ?? (gone = new List<ulong>())).Add(pair.Key);
                continue;
            }
            Animator anim = Puppet.AnimOf(pair.Key);
            Peer p = pair.Value;
            Fit(anim, p.Right, ref p.RightObj, ref p.RightBuilt, true);
            Fit(anim, p.Left, ref p.LeftObj, ref p.LeftBuilt, false);
            // A dancing figure has its hands on its thighs, and nobody takes a tool to bed: what it holds is put out of
            // sight until that is over.
            bool dancing = Emote.IsDancing(pair.Key) || SitSync.IsLying(pair.Key);
            if (p.LeftObj != null && p.LeftObj.activeSelf == dancing) p.LeftObj.SetActive(!dancing);
            // While the figure smokes, the right hand holds the cigarette at the lips: a tool in that hand is put out of
            // sight until it is done (following the hand, a crowbar or an axe would go through the face).
            if (p.RightObj != null)
            {
                bool smoking = anim != null && anim.GetComponent<PuppetSmoke>() != null;
                bool hide = smoking || dancing;
                if (p.RightObj.activeSelf == hide)
                {
                    p.RightObj.SetActive(!hide);
                    if (smoking) Note("smokehide." + pair.Key, "held: the right-hand item is hidden while the figure smokes");
                }
            }
            else FigurePose.Stop(anim, FigurePose.Layer.Swing);
            Strum(anim, p);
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
        Transform chest = GuitarChest(anim, kit);
        Transform bone = chest ?? Bone(anim, "", rightHand);
        if (bone == null)
        {
            Note("nobone." + want.ItemId, "held: no hand bone on the figure for item " + want.ItemId);
            return;
        }
        // A pivot in the palm, turned like the bone, its scale cancelling the bone's: the item under it keeps its own
        // proportions however it is turned (scaled on the bone itself, a turned item was stretched along the wrong axes).
        string palmFrom;
        Vector3 palm = Vector3.zero;
        if (chest == null) palm = PalmOf(bone, anim, rightHand, out palmFrom);
        else palmFrom = "the guitar animation";
        obj = new GameObject("Coop held " + want.ItemId);
        obj.transform.SetParent(bone, false);
        obj.transform.localPosition = palm;
        obj.transform.localRotation = Quaternion.identity;
        Vector3 lossy = bone.lossyScale;
        if (Mathf.Abs(lossy.x) > 1e-4f && Mathf.Abs(lossy.y) > 1e-4f && Mathf.Abs(lossy.z) > 1e-4f) obj.transform.localScale = new Vector3(1f / lossy.x, 1f / lossy.y, 1f / lossy.z);
        GameObject model = UnityEngine.Object.Instantiate(kit.Model, obj.transform);
        model.name = "model " + want.ItemId;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;
        ReadGrip(kit, model);
        Vector3 grip = obj.transform.position;
        string placed = "centred";
        MeshFilter guitar = chest == null ? null : model.GetComponentInChildren<MeshFilter>(true);
        if (guitar != null)
        {
            model.transform.rotation = chest.rotation * FigureClips.GuitarTurn * Quaternion.Inverse(Quaternion.Inverse(model.transform.rotation) * guitar.transform.rotation);
            model.transform.position += chest.position + chest.rotation * FigureClips.GuitarAt - guitar.transform.position;
            placed = "in front of the chest";
        }
        else if (kit.HasGrip)
        {
            // A long tool: the handle through the fist (the hand bone's z), the head ahead of the figure, the blade toward
            // the fingers; gripped near the handle's end.
            Vector3 through = bone.forward;
            if (Vector3.Dot(through, anim.transform.forward) < 0f) through = -through;
            model.transform.rotation = Quaternion.LookRotation(through, bone.up) * Quaternion.Inverse(Quaternion.LookRotation(kit.GripAlong, kit.GripBlade));
            model.transform.position += grip - model.transform.TransformPoint(kit.GripAt);
            placed = "gripped at the handle";
        }
        else model.transform.position += grip - Center(model, grip);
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
        // The puppet's skeleton can sit under a switched-off part of the copied body: the skin still follows it, but an
        // item hung on the bone is switched off with it. Then the item hangs on the nearest live parent and follows.
        string how = "on bone";
        if (!bone.gameObject.activeInHierarchy)
        {
            Transform live = Live(bone);
            if (live != bone)
            {
                Vector3 offset = Quaternion.Inverse(bone.rotation) * (obj.transform.position - bone.position);
                Quaternion turn = Quaternion.Inverse(bone.rotation) * obj.transform.rotation;
                obj.transform.SetParent(live, true);
                HeldFollow follow = obj.AddComponent<HeldFollow>();
                follow.Target = bone;
                follow.Offset = offset;
                follow.Turn = turn;
                how = "following bone (switched off under " + Inactive(bone) + ", hung on " + live.name + ")";
            }
        }
        Note("fit." + want.ItemId + "." + (rightHand ? "R" : "L"), "held: showing item " + want.ItemId + " " + how + " " + bone.name + " (" + placed + ", grip point " + palm.ToString("0.000") + " in the hand from " + palmFrom
            + "), bone scale " + lossy.ToString("0.000") + ", item world scale " + model.transform.lossyScale.ToString("0.00") + ", layer " + layer + ", " + shown + " renderer(s), "
            + Vector3.Distance(Center(obj, bone.position), bone.position).ToString("0.00") + " m from the hand, active " + obj.activeInHierarchy);
    }

    private static readonly string[] Knuckles = { "f_index.01", "f_middle.01", "f_pinky.01", "thumb.01" };

    // The grip point in the hand bone's own space: in the palm, from where the figure's knuckles and thumb root sit
    // (the bone's origin is the wrist). By bone name first (the game's bodies use these), else the humanoid finger bones.
    private static Vector3 PalmOf(Transform bone, Animator anim, bool rightHand, out string from)
    {
        float[][] at = new float[4][];
        Transform[] found = new Transform[4];
        foreach (Transform t in bone.GetComponentsInChildren<Transform>(true))
        {
            for (int i = 0; i < Knuckles.Length; i++)
            {
                if (found[i] == null && t.name.StartsWith(Knuckles[i], StringComparison.Ordinal)) found[i] = t;
            }
        }
        from = "knuckle bones";
        if (found[0] == null || found[2] == null || found[3] == null)
        {
            from = "humanoid finger bones";
            if (anim != null && anim.isHuman)
            {
                found[0] = anim.GetBoneTransform(rightHand ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
                found[1] = anim.GetBoneTransform(rightHand ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                found[2] = anim.GetBoneTransform(rightHand ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
                found[3] = anim.GetBoneTransform(rightHand ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal);
            }
        }
        for (int i = 0; i < 4; i++)
        {
            if (found[i] == null) continue;
            Vector3 p = bone.InverseTransformPoint(found[i].position);
            at[i] = new[] { p.x, p.y, p.z };
        }
        float[] palm;
        if (!GripMath.Palm(at[0], at[1], at[2], at[3], out palm))
        {
            from = "a fixed guess (no finger bones found)";
            palm = GripMath.FallbackPalm;
        }
        return new Vector3(palm[0], palm[1], palm[2]);
    }

    // The bone itself when it is switched on, else its nearest switched-on parent (the bone when there is none).
    internal static Transform Live(Transform bone)
    {
        for (Transform t = bone; t != null; t = t.parent) if (t.gameObject.activeInHierarchy) return t;
        return bone;
    }

    private static string Inactive(Transform t)
    {
        string top = "?";
        for (; t != null; t = t.parent) if (!t.gameObject.activeSelf) top = t.name;
        return top;
    }

    // A figure with a guitar holds it in front of the chest, and strums while its notes sound.
    private static void Strum(Animator anim, Peer p)
    {
        if (anim == null) return;
        bool guitar = (p.RightObj != null && p.RightObj.activeSelf && KitOf(p.Right.ItemId).Guitar) || (p.LeftObj != null && p.LeftObj.activeSelf && KitOf(p.Left.ItemId).Guitar);
        float now = Time.unscaledTime;
        if (p.Source != null && p.Source.isPlaying) p.PlaysUntil = now + PlayOn;
        if (guitar) FigurePose.Play(anim, FigurePose.Layer.GuitarHold, FigureClips.Get(FigureClips.GuitarHold), 0f);
        else FigurePose.Stop(anim, FigurePose.Layer.GuitarHold);
        if (guitar && now < p.PlaysUntil) FigurePose.Play(anim, FigurePose.Layer.GuitarPlay, FigureClips.Get(FigureClips.GuitarPlay), 0f);
        else FigurePose.Stop(anim, FigurePose.Layer.GuitarPlay);
    }

    // The chest the guitar hangs on, null when this body cannot hold it that way.
    private static Transform GuitarChest(Animator anim, Kit kit)
    {
        EmoteClip clip = kit.Guitar ? FigureClips.Get(FigureClips.GuitarHold) : null;
        if (clip == null) return null;
        for (int i = 0; i < clip.Bones.Length; i++) if (FigurePose.Bone(anim, clip.Bones[i]) == null) return null;
        return FigurePose.Bone(anim, FigureClips.GuitarBone);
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
        // The same note again within a tenth of a second is a duplicate, not a new pluck: let it ring.
        if (p.Source.isPlaying && p.Source.clip == snd.Clip && p.Source.time < 0.1f) return;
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
                kit.Guitar = wield.GetComponentInChildren<WieldableGuitar>(true) != null;
                PlayerHandItems.IPlayerHandItem hand = wield.GetComponent<PlayerHandItems.IPlayerHandItem>();
                GameObject third = hand == null ? null : hand.objectThirdPerson;
                GameObject first = hand == null ? null : hand.objectFirstPerson;
                List<MeshFilter> firstMeshes = ShownMeshes(first);
                List<MeshFilter> thirdMeshes = ShownMeshes(third);
                List<string> thirdNames = Names(thirdMeshes);
                if (third != null)
                {
                    foreach (SkinnedMeshRenderer s in third.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (s.sharedMesh != null && s.sharedMesh.vertexCount > 0 && !thirdNames.Contains(s.sharedMesh.name)) thirdNames.Add(s.sharedMesh.name);
                    }
                }
                if (GripMath.UseFirstPerson(thirdNames, Names(firstMeshes)))
                {
                    kit.Model = FromMeshes(firstMeshes, first.transform, itemId);
                    CoopLog.Log.Info("held: item " + itemId + "'s third-person model shows " + (thirdNames.Count == 0 ? "no drawn mesh" :string.Join(",", thirdNames.ToArray()))
                        + ", its first-person mesh " + string.Join(",", Names(firstMeshes).ToArray()) + " is shown instead");
                }
                else if (third != null)
                {
                    kit.Model = UnityEngine.Object.Instantiate(third, holder.transform);
                    kit.Model.name = "Coop held model " + itemId;
                    Strip(kit.Model);
                    // A flashlight's own light would shine always; LightSync lights it only while it is on.
                    if (LightSync.IsFlashlight(wield)) foreach (Light l in kit.Model.GetComponentsInChildren<Light>(true)) UnityEngine.Object.DestroyImmediate(l);
                }
                if (kit.Model != null) kit.Model.SetActive(true);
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

    // The meshes a model shows: switched on (below its root, which the game switches with the camera), drawn, with
    // vertices, and only the first level of detail.
    private static List<MeshFilter> ShownMeshes(GameObject root)
    {
        List<MeshFilter> list = new List<MeshFilter>();
        if (root == null) return list;
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh m = mf.sharedMesh;
            if (m == null || m.vertexCount == 0) continue;
            MeshRenderer r = mf.GetComponent<MeshRenderer>();
            if (r == null || !r.enabled) continue;
            int lod = m.name.LastIndexOf("_LOD", StringComparison.OrdinalIgnoreCase);
            int level;
            if (lod >= 0 && int.TryParse(m.name.Substring(lod + 4), out level) && level > 0) continue;
            bool on = true;
            for (Transform t = mf.transform; t != null && t != root.transform; t = t.parent) if (!t.gameObject.activeSelf) { on = false; break; }
            if (on) list.Add(mf);
        }
        return list;
    }

    private static List<string> Names(List<MeshFilter> meshes)
    {
        List<string> names = new List<string>();
        foreach (MeshFilter mf in meshes) if (!names.Contains(mf.sharedMesh.name)) names.Add(mf.sharedMesh.name);
        return names;
    }

    // A plain model of the given meshes, placed as they sit under root: no scripts, physics or animation to strip.
    private static GameObject FromMeshes(List<MeshFilter> meshes, Transform root, int itemId)
    {
        GameObject model = new GameObject("Coop held model " + itemId);
        model.transform.SetParent(holder.transform, false);
        // In the frame of the biggest mesh, not the first-person rig's: there the tool lies tilted, and its box in the
        // model's space is no longer long and thin (the pickaxe and crowbar were then held by the middle).
        MeshFilter main = meshes[0];
        foreach (MeshFilter mf in meshes) if (mf.sharedMesh.vertexCount > main.sharedMesh.vertexCount) main = mf;
        Quaternion mainTurn = (root.worldToLocalMatrix * main.transform.localToWorldMatrix).rotation;
        Matrix4x4 toRoot = Matrix4x4.Rotate(Quaternion.Inverse(mainTurn)) * root.worldToLocalMatrix;
        Bounds size = new Bounds();
        bool any = false;
        foreach (MeshFilter mf in meshes)
        {
            Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
            GameObject part = new GameObject(mf.name);
            part.transform.SetParent(model.transform, false);
            part.transform.localPosition = m.GetColumn(3);
            part.transform.localRotation = m.rotation;
            part.transform.localScale = m.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = mf.GetComponent<MeshRenderer>().sharedMaterials;
            Bounds b = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!any) { size = new Bounds(p, Vector3.zero); any = true; }
                else size.Encapsulate(p);
            }
        }
        // A first-person rig can carry a unit scale (centimetres): a hand tool is between 5 cm and 3 m long.
        float longest = Mathf.Max(size.size.x, Mathf.Max(size.size.y, size.size.z));
        float f = longest > 3f ? 0.01f : longest > 0f && longest < 0.05f ? 100f : 1f;
        if (f != 1f && longest * f >= 0.05f && longest * f <= 3f)
        {
            foreach (Transform part in model.transform)
            {
                part.localPosition *= f;
                part.localScale *= f;
            }
            longest *= f;
        }
        CoopLog.Log.Info("held: item " + itemId + " built from " + meshes.Count + " first-person mesh(es), " + longest.ToString("0.00") + " m long");
        return model;
    }

    // Every 10 s, whether a camera actually draws the held models: tells a hidden model from a misplaced one.
    private static void Watch(float now)
    {
        if (now < nextWatch || watchLines >= 24) return;
        nextWatch = now + 10f;
        foreach (KeyValuePair<ulong, Peer> pair in peers)
        {
            foreach (GameObject obj in new[] { pair.Value.RightObj, pair.Value.LeftObj })
            {
                if (obj == null) continue;
                Animator anim = Puppet.AnimOf(pair.Key);
                bool drawn = false, bodyDrawn = false;
                Bounds b = new Bounds(obj.transform.position, Vector3.zero);
                int n = 0;
                foreach (Renderer r in obj.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.isVisible) drawn = true;
                    if (n++ == 0) b = r.bounds; else b.Encapsulate(r.bounds);
                }
                if (anim != null) foreach (SkinnedMeshRenderer r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(false)) if (r.isVisible) bodyDrawn = true;
                Transform shell = Puppet.ShellOf(pair.Key);
                watchLines++;
                CoopLog.Log.Info("held: watch " + obj.name + (pair.Key == MirrorId ? " on the mirror" : " on " + Session.DisplayName(pair.Key)) + ": active " + obj.activeInHierarchy
                    + ", drawn by a camera " + drawn + ", figure drawn " + bodyDrawn + ", size " + b.size.ToString("0.00") + " m, item world scale "
                    + (obj.transform.childCount > 0 ? obj.transform.GetChild(0) : obj.transform).lossyScale.ToString("0.00")
                    + ", " + (shell == null ? "no figure" : Vector3.Distance(b.center, shell.position).ToString("0.00") + " m from the figure's feet") + ", layer " + obj.layer);
            }
        }
    }

    internal static void Strip(GameObject root)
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
        LightSync.Forget(id);
        if (!peers.TryGetValue(id, out p)) return;
        peers.Remove(id);
        Drop(ref p.RightObj, ref p.RightBuilt);
        Drop(ref p.LeftObj, ref p.LeftBuilt);
        if (p.Source != null) UnityEngine.Object.Destroy(p.Source.gameObject);
    }

    public static void Reset()
    {
        foreach (ulong id in new List<ulong>(peers.Keys)) Forget(id);
        LightSync.Reset();
        sentRight = null;
        sentLeft = null;
        sentAt = 0f;
        noted.Clear();
        watchLines = 0;
    }
}

// Keeps a held item on a hand bone it cannot be parented to.
internal sealed class HeldFollow : MonoBehaviour
{
    public Transform Target;
    public Vector3 Offset;
    public Quaternion Turn = Quaternion.identity;

    private void LateUpdate()
    {
        Step();
    }

    internal void Step()
    {
        if (Target == null)
        {
            Destroy(gameObject);
            return;
        }
        transform.SetPositionAndRotation(Target.position + Target.rotation * Offset, Target.rotation * Turn);
    }
}
