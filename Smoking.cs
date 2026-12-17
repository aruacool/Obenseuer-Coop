using System;
using System.Collections.Generic;
using HarmonyLib;
using OS.Items;
using UnityEngine;

// A little smoking animation. The game itself only plays a sound when you smoke. Now, in first person, the cigarette
// comes up to your mouth, its tip glows, it goes down and you breathe out a puff. Other players (and your own body
// in third person) raise the cigarette to the figure's mouth with the right arm and puff out smoke.
internal static class Smoking
{
    internal const float Length = 6f;
    private const int CigaretteId = 11570;
    private const int CigarId = 15520;
    private const int FirstPersonLayer = 24;
    private static bool installed;
    private static GameObject holder;
    private static readonly Dictionary<int, GameObject> models = new Dictionary<int, GameObject>();
    private static Material smokeMat;
    private static Material emberMat;
    private static bool materialsTried;
    private static AudioClip sound;
    private static bool soundTried;

    internal enum Kind { None, Cigarette, Cigar, Vape }

    public static void Install()
    {
        if (installed) return;
        installed = true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".smoke");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerStats), "UpdateValues", new[] { typeof(ItemData), typeof(ItemConsumable) }),
                prefix: new HarmonyMethod(typeof(Smoking), "UsedPrefix"), postfix: new HarmonyMethod(typeof(Smoking), "UsedPostfix"));
            CoopLog.Log.Info("coop: smoking animation installed");
        }
        catch (Exception e)
        {
            CoopLog.Once("Smoking.Install", e);
            harmony.UnpatchSelf();
        }
    }

    // The item is read before the game runs its effects. ItemData.stack.itemId is often never filled in (-1): the game
    // itself goes by the stack's item reference (ItemData.item), and the slot's own stack is the last resort.
    public static void UsedPrefix(ItemData __0, ItemConsumable __1, out int __state)
    {
        __state = -1;
        try
        {
            if (__1 == null || __1.Type != ItemConsumable.ConsumableType.Smoke || __0 == null) return;
            __state = UsedId(__0);
        }
        catch (Exception e)
        {
            CoopLog.Once("Smoking.UsedPrefix", e);
        }
    }

    private static int UsedId(ItemData d)
    {
        ItemStack[] stacks = { d.stack, d.slotController == null ? null : d.slotController.itemStack };
        foreach (ItemStack s in stacks)
        {
            if (s == null) continue;
            Item item = s.itemReference == null ? null : s.itemReference.Item;
            if (item != null && item.ID > 0) return item.ID;
            if (s.itemId > 0) return s.itemId;
        }
        return -1;
    }

    public static void UsedPostfix(ItemData __0, ItemConsumable __1, int __state)
    {
        try
        {
            if (__1 == null || __1.Type != ItemConsumable.ConsumableType.Smoke || __0 == null) return;
            int id = __state > 0 ? __state : UsedId(__0);
            Kind kind = KindOf(id);
            Tell("smoking: you used item " + id + " (" + kind + ")" + (kind == Kind.None ? ", not shown" : ""));
            if (kind == Kind.None) return;
            Local(id);
            if (Session.IsInLobby) Session.SendAll(HeldSync.Channel, HeldWire.Smoke(id), true);
            if (Plugin.MirrorOn) Remote(0UL, id);
        }
        catch (Exception e)
        {
            CoopLog.Once("Smoking.Used", e);
        }
    }

    private static Item ItemOf(int id)
    {
        return ItemDatabase.instance == null ? null : ItemDatabase.instance.FetchItemByID(id);
    }

    private static int told;

    internal static void Tell(string text)
    {
        if (told++ < 40) CoopLog.Log.Info(text);
    }

    internal static Kind KindOf(int id)
    {
        Item item = ItemOf(id);
        string title = item == null || item.Title == null ? "" : item.Title.ToLowerInvariant();
        if (title.Length == 0 || title.Contains("snus") || title.Contains("pouch")) return Kind.None;
        if (title.Contains("electronic") || title.Contains("vape")) return Kind.Vape;
        if (title.Contains("cigar") && !title.Contains("cigarette")) return Kind.Cigar;
        return Kind.Cigarette;
    }

    private static void Local(int id)
    {
        bool firstPerson = ThirdPersonCameraCollision.instance == null || ThirdPersonCameraCollision.instance.firstperson;
        if (firstPerson)
        {
            int layer;
            Camera cam = ViewCamera(out layer);
            if (cam == null)
            {
                Tell("smoking: no camera to show the cigarette on");
                return;
            }
            GameObject cig = Model(id, layer);
            if (cig == null)
            {
                Tell("smoking: no cigarette model for item " + id);
                return;
            }
            FirstPersonSmoke run = new GameObject("Coop smoking").AddComponent<FirstPersonSmoke>();
            run.Begin(cam, cig, KindOf(id), layer);
            Tell("smoking: first person on camera " + cam.name + " (layer " + layer + ", near " + cam.nearClipPlane.ToString("0.000") + ", time scale " + Time.timeScale.ToString("0.##") + ")");
            return;
        }
        Animator body = GameRefs.LocalAnimator;
        if (body == null)
        {
            Tell("smoking: third person, but your body was not found");
            return;
        }
        StartOn(body, id, false);
        Tell("smoking: third person on " + body.name);
    }

    public static void Remote(ulong from, int id)
    {
        try
        {
            if (KindOf(id) == Kind.None) return;
            Animator anim = Puppet.AnimOf(from);
            if (anim == null)
            {
                CoopLog.Log.Debug("smoke.nofigure", "a smoke from " + Session.DisplayName(from) + " has no figure here");
                return;
            }
            StartOn(anim, id, true);
        }
        catch (Exception e)
        {
            CoopLog.Once("Smoking.Remote", e);
        }
    }

    private static void StartOn(Animator anim, int id, bool withSound)
    {
        PuppetSmoke old = anim.GetComponent<PuppetSmoke>();
        if (old != null) old.Finish();
        GameObject cig = Model(id, anim.gameObject.layer);
        PuppetSmoke run = anim.gameObject.AddComponent<PuppetSmoke>();
        run.Begin(anim, cig, KindOf(id), withSound ? Sound() : null);
    }

    // The camera that draws the first-person hands (layer 24) if there is one, else the main camera.
    private static Camera ViewCamera(out int layer)
    {
        layer = 0;
        Camera best = null;
        foreach (Camera c in Camera.allCameras)
        {
            if (!c.enabled || (c.cullingMask & (1 << FirstPersonLayer)) == 0) continue;
            if (best == null || c.nearClipPlane < best.nearClipPlane) best = c;
        }
        if (best != null)
        {
            layer = FirstPersonLayer;
            return best;
        }
        if (Camera.main != null) return Camera.main;
        foreach (Camera c in Camera.allCameras)
        {
            if (c.enabled && c.targetTexture == null && (best == null || c.depth > best.depth)) best = c;
        }
        return best;
    }

    internal static AudioClip Sound()
    {
        if (soundTried) return sound;
        soundTried = true;
        try { sound = Resources.Load<AudioClip>("Sounds/use/smoke_001"); } catch (Exception e) { CoopLog.Once("Smoking.Sound", e); }
        return sound;
    }

    // ---- models ----

    // A fresh cigarette (or cigar, or e-cig) pointing along +z, centred, about life size, with a glowing tip.
    internal static GameObject Model(int id, int layer)
    {
        Kind kind = KindOf(id);
        Item item = ItemOf(id);
        int show = id;
        if (item != null && item.Categories != null && Array.IndexOf(item.Categories, "Cigarette packs") >= 0) show = kind == Kind.Cigar ? CigarId : CigaretteId;
        GameObject template;
        if (!models.TryGetValue(show, out template))
        {
            template = Build(show, kind);
            models[show] = template;
        }
        GameObject copy = template != null ? UnityEngine.Object.Instantiate(template) : Stick(kind);
        copy.name = "Coop cigarette";
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        copy.SetActive(true);
        return copy;
    }

    private static GameObject Holder()
    {
        if (holder == null)
        {
            holder = new GameObject("Coop smoking models");
            holder.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(holder);
        }
        return holder;
    }

    private static float SizeOf(Kind kind)
    {
        return kind == Kind.Cigar ? 0.14f : kind == Kind.Vape ? 0.11f : 0.085f;
    }

    private static GameObject Build(int id, Kind kind)
    {
        try
        {
            Item item = ItemOf(id);
            GameObject prefab = item == null ? null : item.Prefab;
            if (prefab == null) return null;
            GameObject pivot = new GameObject("Coop cigarette template");
            pivot.transform.SetParent(Holder().transform, false);
            GameObject model = UnityEngine.Object.Instantiate(prefab, pivot.transform);
            HeldSync.Strip(model);
            foreach (LODGroup g in model.GetComponentsInChildren<LODGroup>(true)) UnityEngine.Object.DestroyImmediate(g);
            foreach (Light l in model.GetComponentsInChildren<Light>(true)) UnityEngine.Object.DestroyImmediate(l);
            foreach (ParticleSystem p in model.GetComponentsInChildren<ParticleSystem>(true)) UnityEngine.Object.DestroyImmediate(p.gameObject);
            // Bounds of the meshes in the model's own space (renderer bounds are empty while inactive).
            bool any = false;
            Bounds b = new Bounds();
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds m = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = model.transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            if (!any || b.size.magnitude < 1e-4f)
            {
                UnityEngine.Object.DestroyImmediate(pivot);
                return null;
            }
            Vector3 size = b.size;
            Vector3 axis = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
            float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            float scale = SizeOf(kind) / longest;
            Quaternion turn = Quaternion.FromToRotation(axis, Vector3.forward);
            // The bounds are in the model's own space: scale it, turn its long axis to +z and centre it on the pivot.
            model.transform.localScale = Vector3.one * scale;
            model.transform.localRotation = turn;
            model.transform.localPosition = -(turn * (b.center * scale));
            if (kind != Kind.Vape) Ember(pivot.transform, SizeOf(kind) * 0.5f, kind == Kind.Cigar ? 0.016f : 0.009f);
            CoopLog.Log.Info("coop: smoking model for item " + id + " built from " + prefab.name + " (" + longest.ToString("0.000") + " m scaled to " + SizeOf(kind) + " m)");
            return pivot;
        }
        catch (Exception e)
        {
            CoopLog.Once("Smoking.Build", e);
            return null;
        }
    }

    // When the item has no usable model: a white stick with a glowing tip.
    private static GameObject Stick(Kind kind)
    {
        GameObject pivot = new GameObject("Coop cigarette");
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(pivot.transform, false);
        float len = SizeOf(kind), thick = kind == Kind.Cigar ? 0.018f : 0.008f;
        body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        body.transform.localScale = new Vector3(thick, len * 0.5f, thick);
        Renderer r = body.GetComponent<Renderer>();
        if (r != null && EmberMaterial() != null)
        {
            Material m = new Material(EmberMaterial());
            m.color = kind == Kind.Cigar ? new Color(0.36f, 0.22f, 0.12f) : new Color(0.93f, 0.92f, 0.88f);
            r.sharedMaterial = m;
        }
        if (kind != Kind.Vape) Ember(pivot.transform, len * 0.5f, thick * 1.1f);
        return pivot;
    }

    private static void Ember(Transform pivot, float at, float size)
    {
        if (EmberMaterial() == null) return;
        GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        UnityEngine.Object.DestroyImmediate(tip.GetComponent<Collider>());
        tip.name = "Ember";
        tip.transform.SetParent(pivot, false);
        tip.transform.localPosition = new Vector3(0f, 0f, at);
        tip.transform.localScale = Vector3.one * size;
        Renderer r = tip.GetComponent<Renderer>();
        r.sharedMaterial = EmberMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // ---- materials and smoke ----

    private static void Materials()
    {
        if (materialsTried) return;
        materialsTried = true;
        string[] names = { "Sprites/Default", "Legacy Shaders/Particles/Alpha Blended", "Mobile/Particles/Alpha Blended", "Particles/Standard Unlit", "UI/Default" };
        Shader shader = null;
        foreach (string n in names)
        {
            shader = Shader.Find(n);
            if (shader != null) break;
        }
        if (shader == null)
        {
            CoopLog.Log.Info("coop: no unlit shader found, smoking has no smoke");
            return;
        }
        smokeMat = new Material(shader) { name = "Coop smoke" };
        smokeMat.mainTexture = SoftDot();
        emberMat = new Material(shader) { name = "Coop ember", color = new Color(1f, 0.45f, 0.12f, 1f) };
        CoopLog.Log.Info("coop: smoking uses the " + shader.name + " shader");
    }

    internal static Material EmberMaterial()
    {
        Materials();
        return emberMat;
    }

    private static Texture2D SoftDot()
    {
        const int n = 64;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Coop smoke dot", wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                px[y * n + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            }
        }
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    // A smoke emitter: burst > 0 makes one puff, otherwise a thin wisp while it lives.
    internal static ParticleSystem Smoke(int burst, float size, int layer)
    {
        Materials();
        if (smokeMat == null) return null;
        GameObject go = new GameObject("Coop smoke");
        go.SetActive(false);
        go.layer = layer;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = burst <= 0;
        main.duration = 1f;
        main.startLifetime = burst > 0 ? new ParticleSystem.MinMaxCurve(1.6f, 2.6f) : new ParticleSystem.MinMaxCurve(0.9f, 1.4f);
        main.startSpeed = burst > 0 ? new ParticleSystem.MinMaxCurve(0.08f, 0.28f) : new ParticleSystem.MinMaxCurve(0.01f, 0.04f);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.86f, 0.86f, 0.84f, burst > 0 ? 0.42f : 0.28f);
        main.gravityModifier = -0.012f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 80;
        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = burst > 0 ? 0f : 9f;
        if (burst > 0) em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burst), new ParticleSystem.Burst(0.25f, (short)Mathf.Max(1, burst / 2)) });
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = burst > 0 ? 16f : 4f;
        sh.radius = burst > 0 ? 0.012f : 0.002f;
        ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, burst > 0 ? 3.6f : 2.4f));
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.7f, 0.7f);
        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true;
        noise.strength = burst > 0 ? 0.12f : 0.05f;
        noise.frequency = 0.7f;
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = smokeMat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.SetActive(true);
        return ps;
    }

    // Let a puff play out, then remove it.
    internal static void Fire(ParticleSystem ps)
    {
        if (ps == null) return;
        ps.Play();
        UnityEngine.Object.Destroy(ps.gameObject, 4.5f);
    }

    // Stop a smoke emitter and let what it already made fade before it goes.
    internal static void Release(ParticleSystem ps)
    {
        if (ps == null) return;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        ps.transform.SetParent(null, true);
        UnityEngine.Object.Destroy(ps.gameObject, 3.5f);
    }

    // 0 at rest, 1 at the mouth: up over 0.7 s, held until 2 s, down by 2.7 s.
    internal static float Raise(float t)
    {
        if (t <= 0f || t >= 2.7f) return 0f;
        if (t < 0.7f) return Smooth(t / 0.7f);
        if (t <= 2f) return 1f;
        return 1f - Smooth((t - 2f) / 0.7f);
    }

    internal static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    internal const float ExhaleAt = 2.9f;
}

// First person: the cigarette in front of the camera.
internal sealed class FirstPersonSmoke : MonoBehaviour
{
    private Camera cam;
    private GameObject cig;
    private Transform ember;
    private ParticleSystem wisp;
    private Smoking.Kind kind;
    private int layer;
    private float t;
    private bool exhaled;
    private Vector3 rest, mouth;

    public void Begin(Camera camera, GameObject model, Smoking.Kind k, int drawLayer)
    {
        cam = camera;
        cig = model;
        kind = k;
        layer = drawLayer;
        ember = cig.transform.Find("Ember");
        if (ember != null) baseEmber = ember.localScale.x;
        float near = cam.nearClipPlane + 0.04f;
        rest = new Vector3(0.13f, -0.16f, Mathf.Max(0.3f, near + 0.12f));
        mouth = new Vector3(0.012f, -0.06f, Mathf.Max(0.12f, near));
        if (kind != Smoking.Kind.Vape)
        {
            wisp = Smoking.Smoke(0, 0.025f, 0);
            if (wisp != null) wisp.Play();
        }
    }

    private void LateUpdate()
    {
        try
        {
            t += Time.unscaledDeltaTime;
            if (cam == null || cig == null || t > Smoking.Length)
            {
                Finish();
                return;
            }
            float w = Smoking.Raise(t);
            float show = Smoking.Smooth(t / 0.35f) * (1f - Smoking.Smooth((t - (Smoking.Length - 0.6f)) / 0.6f));
            Vector3 local = Vector3.Lerp(rest, mouth, w) + Vector3.down * 0.2f * (1f - show);
            Quaternion turn = Quaternion.Slerp(Quaternion.Euler(-12f, -28f, 4f), Quaternion.Euler(10f, -6f, 0f), w);
            Transform c = cam.transform;
            cig.transform.position = c.TransformPoint(local);
            cig.transform.rotation = c.rotation * turn;
            if (ember != null && baseEmber > 0f) ember.localScale = Vector3.one * baseEmber * (1f + 0.7f * w + 0.08f * Mathf.Sin(t * 13f));
            if (wisp != null && ember != null) wisp.transform.position = ember.position;
            if (!exhaled && t >= Smoking.ExhaleAt)
            {
                exhaled = true;
                ParticleSystem puff = Smoking.Smoke(kind == Smoking.Kind.Vape ? 26 : kind == Smoking.Kind.Cigar ? 20 : 14, kind == Smoking.Kind.Vape ? 0.09f : 0.07f, 0);
                if (puff != null)
                {
                    puff.transform.position = c.TransformPoint(new Vector3(0f, -0.07f, Mathf.Max(0.22f, cam.nearClipPlane + 0.12f)));
                    puff.transform.rotation = Quaternion.LookRotation(c.forward + Vector3.up * 0.25f);
                    Smoking.Fire(puff);
                }
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("FirstPersonSmoke", e);
            Finish();
        }
    }

    private float baseEmber = -1f;

    public void Finish()
    {
        Smoking.Release(wisp);
        wisp = null;
        if (cig != null) Destroy(cig);
        cig = null;
        Destroy(gameObject);
    }
}

// A figure smokes: the right arm brings the cigarette to the mouth (two-bone reach after the animator), then a puff.
internal sealed class PuppetSmoke : MonoBehaviour
{
    private Animator anim;
    private GameObject cig;
    private Transform ember;
    private Transform upper, lower, hand, head, finger;
    private ParticleSystem wisp;
    private Smoking.Kind kind;
    private float t;
    private bool exhaled;
    private float baseEmber = -1f;

    public void Begin(Animator a, GameObject model, Smoking.Kind k, AudioClip clip)
    {
        anim = a;
        cig = model;
        kind = k;
        if (anim.isHuman)
        {
            upper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            lower = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            head = anim.GetBoneTransform(HumanBodyBones.Head);
            finger = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        }
        if (cig != null)
        {
            ember = cig.transform.Find("Ember");
            if (ember != null) baseEmber = ember.localScale.x;
            if (kind != Smoking.Kind.Vape)
            {
                wisp = Smoking.Smoke(0, 0.03f, 0);
                if (wisp != null) wisp.Play();
            }
        }
        if (clip != null && head != null)
        {
            AudioSource src = head.gameObject.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 1f;
            src.maxDistance = 14f;
            src.volume = 0.7f;
            src.Play();
            Destroy(src, clip.length + 0.2f);
        }
    }

    private void LateUpdate()
    {
        // While a baked animation runs on the body, it calls this after its own pose.
        if (!FigurePose.Running(anim)) Step();
    }

    internal void Step()
    {
        try
        {
            t += Time.unscaledDeltaTime;
            if (anim == null || t > Smoking.Length)
            {
                Finish();
                return;
            }
            Transform body = anim.transform;
            Vector3 fwd = body.forward, up = body.up, right = body.right;
            // The lips: 1.5 cm above the head bone's origin (3.5 cm below put the cigarette under the chin in game). The
            // hand's pose is measured from here, so it rises with the cigarette and keeps holding it.
            Vector3 mouth = head != null ? head.position + fwd * 0.1f + up * 0.015f : body.position + up * 1.6f + fwd * 0.12f;
            float w = Smoking.Raise(t);
            if (upper != null && lower != null && hand != null)
            {
                // The wrist below and in front of the lips, a little to the right, the elbow down and out to the side;
                // then the hand turned so its fingers reach the lips (a wrist at the lips had the hand over the face).
                Reach(upper, lower, hand, mouth + fwd * 0.09f + right * 0.05f - up * 0.10f, w, right * 0.6f - up - fwd * 0.2f);
                Vector3 fingers = finger != null ? finger.position - hand.position : hand.position - lower.position;
                if (fingers.sqrMagnitude > 1e-6f)
                    hand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(fingers, mouth + fwd * 0.02f - hand.position), w) * hand.rotation;
            }
            if (cig != null)
            {
                float show = Smoking.Smooth(t / 0.3f) * (1f - Smoking.Smooth((t - (Smoking.Length - 0.5f)) / 0.5f));
                Vector3 grip = hand != null ? hand.position + (lower != null ? (hand.position - lower.position).normalized * 0.06f : fwd * 0.06f) : body.position + up * 1.0f + right * 0.25f;
                cig.transform.position = Vector3.Lerp(grip, mouth + fwd * 0.045f, w);
                cig.transform.rotation = Quaternion.LookRotation(Vector3.Slerp(fwd - up * 0.2f, fwd - up * 0.12f, w), up);
                cig.transform.localScale = Vector3.one * Mathf.Max(0.001f, show);
                if (ember != null && baseEmber > 0f) ember.localScale = Vector3.one * baseEmber * (1f + 0.7f * w + 0.08f * Mathf.Sin(t * 13f));
                if (wisp != null && ember != null) wisp.transform.position = ember.position;
            }
            if (!exhaled && t >= Smoking.ExhaleAt)
            {
                exhaled = true;
                ParticleSystem puff = Smoking.Smoke(kind == Smoking.Kind.Vape ? 26 : kind == Smoking.Kind.Cigar ? 20 : 14, kind == Smoking.Kind.Vape ? 0.1f : 0.08f, 0);
                if (puff != null)
                {
                    puff.transform.position = mouth + fwd * 0.06f;
                    puff.transform.rotation = Quaternion.LookRotation(fwd + up * 0.35f);
                    Smoking.Fire(puff);
                }
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("PuppetSmoke", e);
            Finish();
        }
    }

    // Two-bone reach with a pole: the elbow goes where the arm's lengths allow, on the pole's side of the shoulder-target
    // line (down and out, so it neither folds across the chest nor sinks into the torso); the upper arm points at that
    // elbow, then the forearm at the target. w blends it in.
    private static void Reach(Transform a, Transform b, Transform c, Vector3 target, float w, Vector3 pole)
    {
        if (w <= 0.001f) return;
        float lab = (b.position - a.position).magnitude, lcb = (c.position - b.position).magnitude;
        if (lab < 1e-3f || lcb < 1e-3f) return;
        Vector3 to = target - a.position;
        float dist = to.magnitude;
        if (dist < 1e-3f) return;
        Vector3 dir = to / dist;
        dist = Mathf.Clamp(dist, Mathf.Abs(lab - lcb) + 1e-3f, (lab + lcb) * 0.999f);
        float along = (lab * lab + dist * dist - lcb * lcb) / (2f * dist);
        float side = Mathf.Sqrt(Mathf.Max(0f, lab * lab - along * along));
        Vector3 bend = pole - dir * Vector3.Dot(pole, dir);
        if (bend.sqrMagnitude < 1e-6f) bend = Vector3.Cross(dir, Vector3.up);
        if (bend.sqrMagnitude < 1e-6f) bend = Vector3.Cross(dir, Vector3.right);
        Vector3 elbow = a.position + dir * along + bend.normalized * side;
        a.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(b.position - a.position, elbow - a.position), w) * a.rotation;
        b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(c.position - b.position, target - b.position), w) * b.rotation;
    }

    public void Finish()
    {
        Smoking.Release(wisp);
        wisp = null;
        if (cig != null) Destroy(cig);
        cig = null;
        Destroy(this);
    }

    private void OnDestroy()
    {
        if (cig != null) Destroy(cig);
        Smoking.Release(wisp);
    }
}
