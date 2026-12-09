using System;
using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;
using UnityEngine.SceneManagement;

// A turning picture of the body picked in the body picker, so the player sees what the others will see. It is a copy
// of this player's body (built the way a puppet is) far above the level, dressed like a puppet would be, filmed by its
// own small camera into a texture the picker draws. It exists only while the picker is open.
internal static class BodyPreview
{
    private const int Size = 512;
    private const float TurnSpeed = 30f;
    private static readonly Vector3 Spot = new Vector3(0f, 4000f, 0f);
    private static GameObject root;
    private static GameObject turner;
    private static GameObject eye;
    private static RenderTexture texture;
    private static Appearance ap;
    private static Character placeholder;
    private static Character worn;
    private static readonly List<Material> materials = new List<Material>();
    private static string wanted;
    private static string shown;
    private static int scene;
    private static float buildAt;
    private static bool failed;

    // The picture, or null while it is not ready.
    public static Texture Picture
    {
        get { return root != null && shown != null && shown == wanted ? texture : null; }
    }

    public static bool Failed
    {
        get { return failed; }
    }

    public static void Show(string choice)
    {
        wanted = choice;
    }

    public static void Tick()
    {
        try
        {
            if (!BodyPicker.IsOpen)
            {
                Clear();
                return;
            }
            int now = SceneManager.GetActiveScene().handle;
            if (root != null && now != scene) Clear();
            if (root == null && !Build(now)) return;
            if (turner != null) turner.transform.Rotate(0f, TurnSpeed * Time.unscaledDeltaTime, 0f, Space.World);
            Dress();
        }
        catch (Exception e)
        {
            CoopLog.Once("BodyPreview.Tick", e);
            failed = true;
            Clear();
        }
    }

    public static void Clear()
    {
        if (root != null) UnityEngine.Object.Destroy(root);
        if (eye != null) UnityEngine.Object.Destroy(eye);
        if (placeholder != null) UnityEngine.Object.Destroy(placeholder);
        if (worn != null) UnityEngine.Object.Destroy(worn);
        if (texture != null)
        {
            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
        root = null;
        turner = null;
        eye = null;
        texture = null;
        ap = null;
        placeholder = null;
        worn = null;
        shown = null;
        for (int i = 0; i < materials.Count; i++)
        {
            if (materials[i] != null) UnityEngine.Object.Destroy(materials[i]);
        }
        materials.Clear();
        if (!BodyPicker.IsOpen) failed = false;
    }

    private static bool Build(int now)
    {
        if (failed || !GameRefs.BodyReady || Time.unscaledTime < buildAt) return false;
        buildAt = Time.unscaledTime + 2f;
        scene = now;
        root = new GameObject("CoopBodyPreview");
        root.SetActive(false);
        root.transform.position = Spot;
        turner = new GameObject("Turn");
        turner.transform.SetParent(root.transform, false);
        Animator anim;
        PuppetBody.Build(turner.transform, materials, out anim, out ap, out placeholder);
        texture = new RenderTexture(Size, Size, 24);
        texture.name = "CoopBodyPreview";
        eye = new GameObject("CoopBodyPreviewEye");
        Camera cam = eye.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.12f, 0.11f, 0.1f, 1f);
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 8f;
        cam.fieldOfView = 30f;
        cam.depth = -100f;
        cam.targetTexture = texture;
        eye.transform.position = Spot + new Vector3(0f, 1.05f, 3.6f);
        eye.transform.LookAt(Spot + new Vector3(0f, 0.9f, 0f));
        Light light = eye.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 10f;
        light.intensity = 2.5f;
        root.SetActive(true);
        return true;
    }

    private static void Dress()
    {
        if (ap == null || wanted == null || wanted == shown || !Puppet.LookReady(ap)) return;
        string key;
        bool ok;
        if (BodyChoices.NpcOf(wanted, out key)) ok = NpcBody.Apply(ap, key, ref worn);
        else
        {
            Look look;
            string text = OwnLook();
            ok = text != null && Look.Parse(text, out look) && PlayerLook.Apply(look.ToCore(ap), ap);
            if (ok && worn != null)
            {
                UnityEngine.Object.Destroy(worn);
                worn = null;
            }
        }
        if (ok) shown = wanted;
    }

    // This player's own look, never the NPC they wear now.
    private static string OwnLook()
    {
        string pinned = LookPin.Text();
        if (pinned != null) return pinned;
        if (!PlayerLook.IsAvailable || !GameRefs.AppearanceReady(GameRefs.LocalAppearance)) return null;
        PlayerLook.Look core = PlayerLook.Capture(GameRefs.LocalAppearance);
        return core == null ? null : Look.FromCore(core, GameRefs.LocalAppearance).Text();
    }
}
