using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The offer to watch someone's conversation, as a bubble over that player's head instead of a card on the screen of
// everyone in the area. It answers to Y and N only while it can be seen: on screen and near enough.
internal static class GroupTalkBubble
{
    internal const float MaxDistance = 12f;
    // Within this, a watch offer is taken without asking.
    internal const float AutoWatch = 5f;
    private const float Above = 0.45f;
    private const float Width = 300f, Height = 58f;
    private static GameObject root;
    private static RectTransform card;
    private static TMP_Text text;
    private static Canvas canvas;
    private static ulong talker;
    private static string who, npc;
    private static bool seenLogged;

    internal static bool Visible { get; private set; }

    internal static void Show(ulong starter, string player, string talkingTo)
    {
        talker = starter;
        who = player;
        npc = talkingTo;
        seenLogged = false;
        if (root == null) Build();
        Visible = false;
        root.SetActive(true);
        card.gameObject.SetActive(false);
    }

    internal static void Hide()
    {
        Visible = false;
        talker = 0UL;
        if (root != null) root.SetActive(false);
    }

    // Each frame while the offer is open: follows the talker's head, and says whether the offer can be answered now.
    internal static void Place(float left)
    {
        Visible = false;
        if (root == null || talker == 0UL) return;
        Vector3 at = Vector3.zero;
        Camera cam = Camera.main;
        bool shown = cam != null && Head(out at) && Vector3.Distance(cam.transform.position, at) <= MaxDistance;
        Vector3 screen = shown ? cam.WorldToScreenPoint(at + Vector3.up * Above) : Vector3.zero;
        shown = shown && screen.z > 0.1f && screen.x > -40f && screen.x < Screen.width + 40f && screen.y > 0f && screen.y < Screen.height + 40f;
        if (card.gameObject.activeSelf != shown) card.gameObject.SetActive(shown);
        if (!shown) return;
        float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        float x = Mathf.Clamp(screen.x / scale, Width / 2f + 8f, Screen.width / scale - Width / 2f - 8f);
        float y = Mathf.Clamp(screen.y / scale, 18f, Screen.height / scale - Height - 8f);
        card.anchoredPosition = new Vector2(x, y);
        text.text = "<b>" + who + "</b> <color=#c4ccbf>is talking to</color> <b>" + npc + "</b>\n"
            + "<color=#ffc96b>[Y]</color> Watch   <color=#c4ccbf>[N]</color> No   <color=#8a8a80>" + Mathf.CeilToInt(left) + "s</color>";
        Visible = true;
        if (!seenLogged)
        {
            seenLogged = true;
            CoopLog.Log.Info("coop: the offer to watch " + who + "'s talk is shown over their head");
        }
    }

    // Metres between this player's body and the given player's, or infinity when either is not there.
    internal static float DistanceTo(ulong peer)
    {
        Transform me = GameRefs.LocalPlayer;
        Transform them = Puppet.ShellOf(peer);
        if (me == null || them == null) return float.PositiveInfinity;
        return Vector3.Distance(me.position, them.position);
    }

    private static bool Head(out Vector3 at)
    {
        at = Vector3.zero;
        Animator anim = Puppet.AnimOf(talker);
        if (anim == null || !anim.isActiveAndEnabled) return false;
        Transform head = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        at = head != null ? head.position : anim.transform.position + Vector3.up * 1.7f;
        return true;
    }

    private static void Build()
    {
        root = new GameObject("Coop talk bubble", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        UnityEngine.Object.DontDestroyOnLoad(root);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 29500;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        card = Part("Bubble", root.transform, new Color(0.06f, 0.055f, 0.05f, 0.9f));
        card.anchorMin = card.anchorMax = Vector2.zero;
        card.pivot = new Vector2(0.5f, 0f);
        card.sizeDelta = new Vector2(Width, Height);
        RectTransform line = Part("Line", card, new Color(1f, .79f, .42f, 0.9f));
        line.anchorMin = new Vector2(0f, 1f);
        line.anchorMax = new Vector2(1f, 1f);
        line.pivot = new Vector2(0.5f, 1f);
        line.sizeDelta = new Vector2(0f, 2f);
        RectTransform tail = Part("Tail", card, new Color(0.06f, 0.055f, 0.05f, 0.9f));
        tail.anchorMin = tail.anchorMax = new Vector2(0.5f, 0f);
        tail.sizeDelta = new Vector2(12f, 12f);
        tail.localRotation = Quaternion.Euler(0f, 0f, 45f);
        tail.anchoredPosition = Vector2.zero;
        GameObject label = new GameObject("Text", typeof(RectTransform));
        label.transform.SetParent(card, false);
        TextMeshProUGUI t = label.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = CoopMenu.Font;
        if (font != null) t.font = font;
        t.fontSize = 17f;
        t.richText = true;
        t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(.93f, .88f, .76f);
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform tr = (RectTransform)label.transform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(8f, 4f);
        tr.offsetMax = new Vector2(-8f, -4f);
        text = t;
        root.SetActive(false);
    }

    private static RectTransform Part(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return (RectTransform)go.transform;
    }
}
