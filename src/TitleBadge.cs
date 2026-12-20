using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The title screen: a small "MULTIPLAYER" on the sign, under the right end of the OBENSEUER logo, and this mod's version
// above the game's own in the bottom right corner. Both are the game's UI objects and use its font.
internal static class TitleBadge
{
    private const float Retry = 1f;
    private const int MaxTries = 20;
    private static MainMenu done;
    private static int tries;
    private static float nextTry;
    private static GameObject logoText;
    private static GameObject versionText;

    public static void Tick()
    {
        try
        {
            MainMenu menu = MainMenu.Instance;
            if (menu == null)
            {
                done = null;
                tries = 0;
                return;
            }
            if (menu == done || Time.unscaledTime < nextTry) return;
            nextTry = Time.unscaledTime + Retry;
            ShowVersion version = First<ShowVersion>();
            TextMeshProUGUI like = version == null ? null : version.Versiontext;
            if (like != null)
            {
                if (versionText == null) versionText = Version(like);
                if (logoText == null) logoText = Logo(like);
            }
            bool both = versionText != null && logoText != null;
            if (!both && ++tries < MaxTries) return;
            done = menu;
            CoopLog.Log.Info("title screen: version " + (versionText != null ? "shown" : "not shown") + ", logo text " + (logoText != null ? "shown" : "not shown"));
        }
        catch (Exception e)
        {
            done = MainMenu.Instance;
            CoopLog.Once("TitleBadge.Tick", e);
        }
    }

    private static T First<T>() where T : UnityEngine.Object
    {
        T[] all = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        return all.Length == 0 ? null : all[0];
    }

    private static GameObject Version(TextMeshProUGUI like)
    {
        TextMeshProUGUI text = Text("CoopVersion", like.transform.parent, like);
        RectTransform from = like.rectTransform, rect = text.rectTransform;
        rect.anchorMin = from.anchorMin;
        rect.anchorMax = from.anchorMax;
        rect.pivot = from.pivot;
        // Wider to the left, so the longer text keeps the game's right edge.
        const float more = 120f;
        rect.sizeDelta = from.sizeDelta + new Vector2(more, 0f);
        rect.anchoredPosition = from.anchoredPosition + new Vector2(-more * (1f - from.pivot.x), like.fontSize * 1.3f);
        text.fontSize = like.fontSize;
        text.alignment = like.alignment;
        text.color = like.color;
        text.text = "Multiplayer " + Plugin.LobbyVersion;
        return text.gameObject;
    }

    // The logo picture fills a 1000 x 500 canvas on the sign. The letters end at x 340 and y -30 from its middle; the
    // paint drips under them stop at x 150.
    private static GameObject Logo(TextMeshProUGUI like)
    {
        Transform sign = null;
        foreach (Image image in UnityEngine.Object.FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (image.name != "Logo 2" || image.transform.parent == null || image.transform.parent.name != "Logo") continue;
            sign = image.transform.parent;
            break;
        }
        if (sign == null) return null;
        TextMeshProUGUI text = Text("CoopLogo", sign, like);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(1f, 1f);
        rect.sizeDelta = new Vector2(190f, 40f);
        rect.anchoredPosition = new Vector2(336f, -36f);
        text.fontSize = 28f;
        text.alignment = TextAlignmentOptions.TopRight;
        text.color = CoopMenu.Amber;
        text.text = "MULTIPLAYER";
        text.transform.SetAsLastSibling();
        return text.gameObject;
    }

    private static TextMeshProUGUI Text(string name, Transform parent, TextMeshProUGUI like)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        text.font = like.font;
        text.raycastTarget = false;
        text.richText = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        return text;
    }
}
