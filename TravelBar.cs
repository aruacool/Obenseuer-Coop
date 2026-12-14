using System;
using UnityEngine;
using UnityEngine.UI;

// A thin bar under the crosshair while a trip is being asked of the host or held (containers closing, a live copy
// coming from a guest), in place of the "Travelling to ..." notices. It hides when the loading screen takes over.
internal static class TravelBar
{
    private const float Width = 150f;
    private const float Height = 5f;
    private const float Below = 34f;
    private const float GiveUp = 90f;
    private static GameObject root;
    private static RectTransform fill;
    private static float since = -1f;

    public static void Tick()
    {
        try
        {
            bool waiting = Session.IsInLobby && Session.LocalInWorld && !SaveController.Loading && (FreeRoam.TravelWaiting || HostTravel.Holding);
            float now = Time.unscaledTime;
            if (!waiting || (since >= 0f && now - since > GiveUp))
            {
                if (!waiting) since = -1f;
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (since < 0f) since = now;
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            float t = now - since;
            float part = 0.08f + 0.87f * (1f - Mathf.Exp(-t / 2.5f));
            fill.sizeDelta = new Vector2(Width * part, Height);
        }
        catch (Exception e)
        {
            CoopLog.Once("TravelBar.Tick", e);
        }
    }

    private static void Build()
    {
        root = new GameObject("Coop travel bar", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        UnityEngine.Object.DontDestroyOnLoad(root);
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        RectTransform back = Part("Back", root.transform, new Color(0f, 0f, 0f, 0.55f));
        back.sizeDelta = new Vector2(Width + 2f, Height + 2f);
        back.anchoredPosition = new Vector2(0f, -Below);
        fill = Part("Fill", back, new Color(1f, 1f, 1f, 0.85f));
        fill.anchorMin = fill.anchorMax = new Vector2(0f, 0.5f);
        fill.pivot = new Vector2(0f, 0.5f);
        fill.anchoredPosition = new Vector2(1f, 0f);
        fill.sizeDelta = new Vector2(0f, Height);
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
