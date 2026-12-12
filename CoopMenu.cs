using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MenuButton = UnityEngine.UI.Button;

// Native pause actions and modal screens share the same safe-area placement.
// The full-screen background consumes clicks only while a modal is visible.
internal sealed class CoopMenu
{
    internal static readonly Color Amber = new Color(1f,.79f,.42f);
    internal static readonly Color Muted = new Color(.77f,.80f,.75f);
    private static readonly Color Panel = new Color(.075f,.085f,.08f,.985f);
    private static TMP_FontAsset font;
    private readonly GameObject root;
    private readonly RectTransform card;
    private readonly bool dock;
    private readonly float width, height;
    internal bool Alive { get { return root != null; } }

    internal CoopMenu(string name, float w, float h, bool actions = false)
    {
        width = w;
        height = h;
        dock = actions;
        root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = actions ? 31000 : 32100;
        if (!actions) root.AddComponent<Image>().color = new Color(0,0,0,.68f);
        card = (RectTransform)new GameObject("Panel",typeof(RectTransform),typeof(Image)).transform;
        card.SetParent(root.transform,false);
        card.GetComponent<Image>().color = Panel;
        card.anchorMin = card.anchorMax = new Vector2(0,1);
        card.sizeDelta = new Vector2(w,h);
        if (font == null && PauseMenu.instance != null)
        {
            TMP_Text sample = PauseMenu.instance.GetComponentInChildren<TMP_Text>(true);
            if (sample != null) font = sample.font;
        }
        Fit();
    }

    internal static float Scale(float w,float h,float cw,float ch)
    {
        return Math.Min(Math.Max(.85f, Math.Min(w/1280f,h/760f)), Math.Min(w*.94f/cw,h*.92f/ch));
    }

    internal void Fit()
    {
        Rect area = Screen.safeArea;
        if (area.width <= 0 || area.height <= 0) area = new Rect(0,0,Screen.width,Screen.height);
        float s = Scale(area.width,area.height,width,height);
        card.localScale = new Vector3(s,s,1);
        Vector2 pos = dock ? new Vector2(area.xMax-(width/2+7)*s,area.yMax-(height/2+7)*s) : area.center;
        card.anchoredPosition = new Vector2(pos.x,pos.y-Screen.height);
    }

    internal void Remove()
    {
        if (!Alive) return;
        root.SetActive(false);
        UnityEngine.Object.Destroy(root);
    }

    private GameObject Part(string name,float x,float y,float w,float h,Transform parent=null)
    {
        GameObject go = new GameObject(name,typeof(RectTransform));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent == null ? card : parent,false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
        rect.sizeDelta = new Vector2(w,h);
        rect.anchoredPosition = new Vector2(x,-y);
        return go;
    }

    internal TextMeshProUGUI Text(string value,float x,float y,float w,float h,float size,Color color,Transform parent=null)
    {
        TextMeshProUGUI t = Part("Label",x,y,w,h,parent).AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.richText = false;
        t.raycastTarget = false;
        t.alignment = TextAlignmentOptions.Left;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Ellipsis;
        t.enableAutoSizing = true;
        t.fontSizeMin = Math.Min(size,13);
        t.fontSizeMax = size;
        t.color = color;
        t.text = value;
        return t;
    }

    internal RawImage Picture(float x,float y,float size)
    {
        RawImage image = Part("Portrait",x,y,size,size).AddComponent<RawImage>();
        image.raycastTarget = false;
        return image;
    }

    internal MenuButton Action(string caption,float x,float y,float w,float h,System.Action click)
    {
        GameObject go = Part("Action",x,y,w,h);
        Image bg = go.AddComponent<Image>();
        MenuButton b = go.AddComponent<MenuButton>();
        b.targetGraphic = bg;
        ColorBlock c = b.colors;
        c.normalColor = new Color(.155f,.17f,.155f);
        c.highlightedColor = c.selectedColor = new Color(.36f,.26f,.15f);
        c.pressedColor = new Color(.48f,.33f,.16f);
        c.disabledColor = new Color(.1f,.11f,.1f);
        b.colors = c;
        Text(caption,8,0,w-16,h,18,Amber,go.transform).alignment = TextAlignmentOptions.Center;
        b.onClick.AddListener(() => click());
        return b;
    }

    internal void Search(float x,float y,float w,float h,System.Action<string> changed)
    {
        GameObject go = Part("Search characters",x,y,w,h);
        go.SetActive(false);
        Image bg = go.AddComponent<Image>();
        bg.color = new Color(.15f,.17f,.15f);
        RectTransform viewport = (RectTransform)Part("Viewport",8,0,w-16,h,go.transform).transform;
        viewport.gameObject.AddComponent<RectMask2D>();
        var text = Text("",0,0,w-16,h,17,Color.white,viewport);
        text.enableAutoSizing = false;
        text.fontSize = 17;
        text.overflowMode = TextOverflowModes.Overflow;
        TMP_InputField input = go.AddComponent<TMP_InputField>();
        input.targetGraphic = bg;
        input.textViewport = viewport;
        input.textComponent = text;
        input.placeholder = Text("Search by name or job",0,0,w-16,h,16,Muted,viewport);
        input.richText = false;
        input.characterLimit = 40;
        input.onValueChanged.AddListener(q => changed(q));
        go.SetActive(true);
    }
}
