using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The co-op windows are drawn with Unity's immediate GUI, which the game's own menus (Unity UI) do not see, so a click
// on a co-op button also clicked the menu behind it. While a co-op window or button is on screen, an invisible
// Unity UI block sits under it and takes those clicks. The windows report what they drew each frame.
internal static class UiShield
{
    private const int Order = 32000;
    private static readonly List<Rect> drawn = new List<Rect>();
    private static readonly List<RectTransform> blocks = new List<RectTransform>();
    private static GameObject canvas;
    private static int drawnFrame = -10;

    // Called first in OnGUI: the rects of this frame's repaint replace the last ones.
    public static void BeginFrame()
    {
        Event e = Event.current;
        if (e == null || e.type != EventType.Repaint) return;
        drawn.Clear();
        drawnFrame = Time.frameCount;
    }

    public static void Block(Rect r)
    {
        Event e = Event.current;
        if (e != null && e.type == EventType.Repaint) drawn.Add(r);
    }

    public static void Full()
    {
        Block(new Rect(0f, 0f, Screen.width, Screen.height));
    }

    public static void Tick()
    {
        try
        {
            int wanted = Time.frameCount - drawnFrame > 2 ? 0 : drawn.Count;
            if (wanted == 0 && canvas == null) return;
            if (canvas == null) Make();
            while (blocks.Count < wanted) blocks.Add(NewBlock());
            for (int i = 0; i < blocks.Count; i++)
            {
                bool on = i < wanted;
                if (on)
                {
                    Rect r = drawn[i];
                    blocks[i].anchoredPosition = new Vector2(r.x, -r.y);
                    blocks[i].sizeDelta = new Vector2(r.width, r.height);
                }
                if (blocks[i].gameObject.activeSelf != on) blocks[i].gameObject.SetActive(on);
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("UiShield.Tick", e);
        }
    }

    private static void Make()
    {
        canvas = new GameObject("CoopUiShield");
        UnityEngine.Object.DontDestroyOnLoad(canvas);
        Canvas c = canvas.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = Order;
        canvas.AddComponent<GraphicRaycaster>();
        blocks.Clear();
    }

    private static RectTransform NewBlock()
    {
        GameObject go = new GameObject("Block", typeof(RectTransform));
        go.transform.SetParent(canvas.transform, false);
        Image image = go.AddComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0f);
        image.raycastTarget = true;
        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        go.SetActive(false);
        return rt;
    }
}
