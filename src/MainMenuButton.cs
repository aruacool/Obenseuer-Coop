using System;
using System.Collections.Generic;
using System.Reflection;
using ObenseuerCore;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal static partial class MainMenuButton
{
    private const float RetryInterval = 1f;
    private const float StatusRefreshInterval = 0.5f;
    private const float PressGuard = 0.3f;
    private const int MemberRows = 4;
    private const int PanelButtons = 5;
    private const string ButtonId = "multiplayer";
    private const string ButtonName = "Mod:multiplayer";
    internal const string JoinLabel = "Join world";
    internal const string InviteLabel = "Invite friends";
    internal const string LoadWorldLabel = "Load world";
    private const int LoadCall = 1;
    private const string HostHint = "Invite friends, then Load world.";
    private const string GuestHint = "You play in the host's world. Join when the host is in game.";
    private const string OfflineHint = "Host and load a save, or accept a Steam invite.";
    private const string PendingHint = "Steam is setting up the lobby. This can take a few seconds.";
    private const string LoadWorldFailed = "The main menu is not open, so the load game menu cannot open.";
    private const string OverlayOff = "The Steam overlay is off. Friends can still join from your name in their Steam friends list.";
    private const string InviteFailed = "The Steam invite dialog did not open.";
    private static readonly string[] GridFields = { "newGame", "loadGame", "options", "unknown", "credits", "quit" };
    private static readonly Dictionary<string, FieldInfo> GridInfos = GridFieldInfos();
    private static readonly List<Transform> hidden = new List<Transform>();
    private static readonly TMP_Text[] rows = new TMP_Text[MemberRows];
    private static readonly UnityEngine.UI.Button[] buttons = new UnityEngine.UI.Button[PanelButtons];
    private static MainMenu attached;
    private static GameObject panel;
    private static GameObject blocker;
    private static TMP_Text status;
    private static TMP_Text message;
    private static int shownLayout = -1;
    private static int joinSlot = -1;
    private static string notice = "";
    private static float nextAttempt;
    private static float nextStatusRefresh;
    private static bool controlsHeld;
    private static bool closePending;
    private static int pendingCall;
    private static bool releasePending;
    private static bool loadClosed;
    private static string lastLabel = "";
    private static float lastPressAt = -1000f;
    private static int closedFrame = -1;
    private static TMP_Text title;
    private static readonly RawImage[] portraits = new RawImage[MemberRows];
    private static readonly TMP_Text[] locations = new TMP_Text[MemberRows];
    private static RectTransform lobbyRoot;
    private static Rect lastBounds;
    private static int lastCount;
    private static bool openOnInvite;

    internal static void OpenOnInvite()
    {
        if (GameRefs.LocalPlayer != null) return;
        openOnInvite = true;
    }

    public static void Init()
    {
        if (!MainMenuButtons.Add(ButtonId, "MULTIPLAYER", OpenPanel)) CoopLog.Log.Error("main menu button " + ButtonId + " not added: the id is taken");
    }

    public static void Tick()
    {
        try
        {
            if (releasePending)
            {
                releasePending = false;
                Release();
                if (loadClosed)
                {
                    loadClosed = false;
                    if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                }
            }
            if (closePending)
            {
                closePending = false;
                int call = pendingCall;
                pendingCall = 0;
                releasePending = call != 0;
                loadClosed = call != 0;
                ClosePanel();
                if (call == LoadCall) LoadWorld();
                else if (call == NewCall) NewWorld();
            }
            MainMenu menu = MainMenu.Instance;
            if (menu == null)
            {
                attached = null;
                Restore();
                return;
            }
            if (menu == attached && panel != null)
            {
                if (openOnInvite && !panel.activeSelf && menu.currentMenu == MainMenu.CurrentWindow.Main)
                {
                    openOnInvite = false;
                    CoopLog.Log.Info("Multiplayer panel opened for the Steam invite");
                    OpenPanel();
                }
                if (panel.activeSelf)
                {
                    FitPanel();
                    if (CloseRequested()) Press("Back", BackPressed);
                    KeepPanelSelected();
                }
                if (!Showing() && controlsHeld && !releasePending) Release();
                UpdateStatus();
                return;
            }
            if (Time.unscaledTime < nextAttempt) return;
            nextAttempt = Time.unscaledTime + RetryInterval;
            Attach(menu);
        }
        catch (Exception e)
        {
            CoopLog.Once("MainMenuButton.Tick", e);
        }
    }

    private static void Attach(MainMenu menu)
    {
        if (panel == null) BuildPanel(FindTemplate());
        if (panel == null) return;
        attached = menu;
        CoopLog.Log.Info("Multiplayer panel ready on the main menu");
    }

    private static UnityEngine.UI.Button FindTemplate()
    {
        MainMenu menu = MainMenu.Instance;
        if (menu == null) return null;
        UnityEngine.UI.Button fallback = null;
        foreach (UnityEngine.UI.Button button in menu.GetComponentsInChildren<UnityEngine.UI.Button>(true))
        {
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentTarget(i) != menu) continue;
                if (button.onClick.GetPersistentMethodName(i) == "LoadGame") return button;
                if (fallback == null) fallback = button;
            }
        }
        return fallback;
    }

    private static UnityEngine.UI.Button OwnButton()
    {
        MainMenu menu = MainMenu.Instance;
        if (menu == null) return null;
        foreach (UnityEngine.UI.Button button in menu.GetComponentsInChildren<UnityEngine.UI.Button>(true))
        {
            if (button.name == ButtonName) return button;
        }
        return null;
    }

    internal static UnityEngine.UI.Button CloneButton(UnityEngine.UI.Button template, Transform parent, string name, string label, Action onClick)
    {
        GameObject copy = (GameObject)UnityEngine.Object.Instantiate(template.gameObject, parent, false);
        StripLocalization(copy);
        TMP_Text[] texts = copy.GetComponentsInChildren<TMP_Text>(true);
        if (texts.Length == 0)
        {
            UnityEngine.Object.Destroy(copy);
            CoopLog.Once("MainMenuButton.label", "template button has no TMP label");
            return null;
        }
        foreach (TMP_Text text in texts)
        {
            text.text = label;
        }
        copy.name = name;
        UnityEngine.UI.Button button = copy.GetComponent<UnityEngine.UI.Button>();
        button.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
        button.onClick.AddListener(() => onClick());
        copy.SetActive(true);
        return button;
    }

    private static void StripLocalization(GameObject root)
    {
        foreach (Component component in root.GetComponentsInChildren<Component>(true))
        {
            if (component != null && component.GetType().FullName.StartsWith("UnityEngine.Localization", StringComparison.Ordinal))
            {
                UnityEngine.Object.DestroyImmediate(component);
            }
        }
    }

    private static List<Transform> GridButtons()
    {
        List<Transform> cells = new List<Transform>();
        foreach (MainMenuNavigationHelper helper in UnityEngine.Object.FindObjectsByType<MainMenuNavigationHelper>(FindObjectsSortMode.None))
        {
            foreach (string field in GridFields)
            {
                UnityEngine.UI.Button cell = GridButton(helper, field);
                if (cell != null) cells.Add(cell.transform);
            }
        }
        return cells;
    }

    private static Dictionary<string, FieldInfo> GridFieldInfos()
    {
        Dictionary<string, FieldInfo> infos = new Dictionary<string, FieldInfo>();
        foreach (string field in GridFields)
        {
            infos[field] = typeof(MainMenuNavigationHelper).GetField(field, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        }
        return infos;
    }

    private static UnityEngine.UI.Button GridButton(MainMenuNavigationHelper helper, string field)
    {
        FieldInfo info = GridInfos[field];
        return info == null ? null : info.GetValue(helper) as UnityEngine.UI.Button;
    }

    private static void BuildPanel(UnityEngine.UI.Button template)
    {
        if (template == null) return;
        Canvas canvas = template.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        // The menu camera can pan and crop the original canvas. Use screen pixels
        // for the modal while retaining the game buttons and EventSystem.
        GameObject root = new GameObject("Mod:Lobby canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, template.gameObject.scene);
        Canvas overlay = root.GetComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder = 30000;
        lobbyRoot = (RectTransform)root.transform;
        panel = new GameObject("Mod:Multiplayer panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(lobbyRoot, false);
        panel.GetComponent<Image>().color = new Color(.075f, .085f, .08f, .98f);
        JoinBlocker(lobbyRoot);
        title = CloneLabel(template, "MULTIPLAYER", 36f);
        CoopMenu.LobbyFont = title.font;
        title.color = new Color(1f, .79f, .42f);
        status = CloneLabel(template, "", 24f);
        message = CloneLabel(template, "", 20f);
        message.textWrappingMode = TextWrappingModes.Normal;
        for (int i = 0; i < rows.Length; i++)
        {
            GameObject avatar = new GameObject("Member portrait", typeof(RectTransform), typeof(RawImage));
            avatar.transform.SetParent(panel.transform, false);
            portraits[i] = avatar.GetComponent<RawImage>();
            portraits[i].raycastTarget = false;
            rows[i] = CloneLabel(template, "", 22f);
            locations[i] = CloneLabel(template, "", 17f);
            locations[i].alignment = TextAlignmentOptions.Right;
            locations[i].color = new Color(.76f, .82f, .75f);
        }
        for (int i = 0; i < buttons.Length; i++)
            buttons[i] = CloneButton(template, panel.transform, "Mod:Lobby " + i, "", () => { });
        panel.SetActive(false);
        shownLayout = -1;
    }

    private static void JoinBlocker(Transform root)
    {
        blocker = new GameObject("Mod:Multiplayer blocker", typeof(RectTransform), typeof(Image));
        blocker.transform.SetParent(root, false);
        RectTransform rect = (RectTransform)blocker.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = blocker.GetComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0.6f);
        image.raycastTarget = true;
        blocker.transform.SetSiblingIndex(panel.transform.GetSiblingIndex());
        blocker.SetActive(false);
    }

    private static TMP_Text CloneLabel(UnityEngine.UI.Button template, string label, float maxSize)
    {
        TMP_Text source = template.GetComponentInChildren<TMP_Text>(true);
        GameObject copy = (GameObject)UnityEngine.Object.Instantiate(source.gameObject, panel.transform, false);
        StripLocalization(copy);
        TMP_Text text = copy.GetComponent<TMP_Text>();
        text.richText = false;
        text.fontStyle &= ~FontStyles.Underline;
        text.text = label;
        text.alignment = TextAlignmentOptions.Left;
        text.raycastTarget = false;
        text.margin = Vector4.zero;
        text.enableAutoSizing = true;
        text.fontSizeMin = 10f;
        text.fontSizeMax = maxSize;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.color = Color.white;
        copy.SetActive(true);
        return text;
    }

    private static void Place(Component item, float x, float y, float width, float height)
    {
        RectTransform rect = (RectTransform)item.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(.5f, .5f);
        rect.localScale = Vector3.one;
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x + width / 2f, -y - height / 2f);
    }

    private static void FitPanel()
    {
        Rect bounds = Screen.safeArea;
        if (bounds.width <= 0 || bounds.height <= 0) bounds = new Rect(0, 0, Screen.width, Screen.height);
        // Convert bottom-left screen coordinates to top-left UI offsets.
        bounds.y = Screen.height - bounds.yMax;
        int count = 0;
        while (count < buttons.Length && buttons[count].gameObject.activeSelf) count++;
        if (bounds.width <= 0 || bounds.height <= 0 || (bounds == lastBounds && count == lastCount)) return;
        lastBounds = bounds;
        lastCount = count;
        float scale = LobbyLayout.Scale(bounds.width, bounds.height);
        float[,] b = LobbyLayout.Fit(bounds.width / scale, bounds.height / scale, count);
        Place(panel.transform, bounds.center.x - b[0,2]/2f, bounds.center.y - b[0,3]/2f, b[0,2], b[0,3]);
        panel.transform.localScale = new Vector3(scale, scale, 1f);
        for (int i = 1; i < b.GetLength(0); i++)
        {
            float x = b[i,0]-b[0,0], y = b[i,1]-b[0,1], w = b[i,2], h = b[i,3];
            if (i == LobbyLayout.Title) Place(title,x,y,w,h);
            else if (i == LobbyLayout.Status) Place(status,x,y,w,h);
            else if (i == LobbyLayout.Hint) Place(message,x,y,w,h);
            else if (i >= LobbyLayout.FirstButton) Place(buttons[i-LobbyLayout.FirstButton],x,y,w,h);
            else
            {
                int row = i - LobbyLayout.FirstMember;
                Place(portraits[row],x,y,h,h);
                Place(rows[row],x+h+6f,y,w*.72f-h-8f,h);
                Place(locations[row],x+w*.72f,y,w*.28f,h);
            }
        }
    }

    private static void OpenPanel()
    {
        MainMenu menu = MainMenu.Instance;
        if (menu == null || menu.currentMenu != MainMenu.CurrentWindow.Main)
        {
            CoopLog.Log.Info("Multiplayer button ignored: the main menu is not on the main screen");
            return;
        }
        UnityEngine.UI.Button own = OwnButton();
        if (panel == null || Showing() || own == null || closedFrame == Time.frameCount) return;
        Transform parent = own.transform.parent;
        foreach (Transform cell in GridButtons())
        {
            Hide(cell);
        }
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform sibling = parent.GetChild(i);
            if (sibling != panel.transform && sibling.name.StartsWith("Mod:", StringComparison.Ordinal)) Hide(sibling);
        }
        notice = "";
        releasePending = false;
        Hold();
        ShowPanel();
    }

    private static void ShowPanel()
    {
        lastCount = -1;
        blocker.transform.SetAsLastSibling();
        panel.transform.SetAsLastSibling();
        blocker.SetActive(true);
        panel.SetActive(true);
        shownLayout = -1;
        RefreshPanel();
        Select(FirstUsable());
    }

    private static bool Showing()
    {
        return panel.activeSelf;
    }

    private static void Hold()
    {
        if (controlsHeld) return;
        controlsHeld = true;
        MainMenuButtons.SetControlsEnabled(false);
    }

    private static void Release()
    {
        if (!controlsHeld) return;
        controlsHeld = false;
        MainMenuButtons.SetControlsEnabled(true);
    }

    private static void ClosePanel()
    {
        closedFrame = Time.frameCount;
        closePending = false;
        pendingCall = 0;
        Restore();
        Select(OwnButton());
    }

    private static void Hide(Transform item)
    {
        if (!item.gameObject.activeSelf) return;
        item.gameObject.SetActive(false);
        hidden.Add(item);
    }

    private static void Restore()
    {
        foreach (Transform item in hidden)
        {
            if (item != null) item.gameObject.SetActive(true);
        }
        hidden.Clear();
        if (panel != null) panel.SetActive(false);
        if (blocker != null) blocker.SetActive(false);
        closePending = false;
        pendingCall = 0;
        newWorldArmed = false;
        if (!releasePending) Release();
    }

    private static void KeepPanelSelected()
    {
        if (EventSystem.current == null) return;
        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected != null && selected.activeInHierarchy && selected.transform.IsChildOf(panel.transform)) return;
        Select(FirstUsable());
    }

    private static UnityEngine.UI.Button FirstUsable()
    {
        foreach (UnityEngine.UI.Button button in buttons)
        {
            if (button != null && button.gameObject.activeSelf && button.interactable) return button;
        }
        return buttons[0];
    }

    private static void Select(Component target)
    {
        if (target == null || EventSystem.current == null) return;
        EventSystem.current.SetSelectedGameObject(target.gameObject);
    }

    private static bool CloseRequested()
    {
        return Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Joystick1Button1);
    }

    private static void UpdateStatus()
    {
        if (panel == null || status == null || !panel.activeSelf || Time.unscaledTime < nextStatusRefresh) return;
        nextStatusRefresh = Time.unscaledTime + StatusRefreshInterval;
        RefreshPanel();
    }

    internal static void JoinStateChanged()
    {
        if (panel != null && panel.activeSelf) RefreshPanel();
    }

    private static void RefreshPanel()
    {
        LobbyStatus state = Lobby.Status;
        bool join = Session.HostInWorld;
        int layout = ((int)state * 2 + (join ? 1 : 0)) * 2 + (Session.HostReload ? 1 : 0);
        if (shownLayout != layout)
        {
            shownLayout = layout;
            ShowButtons(state, join);
        }
        if (joinSlot >= 0) buttons[joinSlot].interactable = Session.JoinBlock().Length == 0 && !Session.JoinPending;
        SetText(status, Session.StatusText);
        FitPanel();
        List<ulong> members = Lobby.Members;
        CoopAvatars.Sync(members);
        for (int i = 0; i < rows.Length; i++)
        {
            bool filled = i < members.Count;
            ulong id = filled ? members[i] : 0;
            portraits[i].enabled = filled;
            portraits[i].texture = filled ? CoopAvatars.Get(id) : null;
            portraits[i].color = filled && portraits[i].texture == null ? CoopAvatars.Tint(id) : Color.white;
            SetText(rows[i], filled ? Session.DisplayName(id) : "");
            bool me = filled && id == Steam.LocalId;
            bool host = filled && id == Lobby.Owner;
            string role = host ? (me ? "Host (you)" : "Host") : me ? "You" :
                (Session.AreaOf(id) == null ? "In menu" : "In world");
            SetText(locations[i], filled ? role : "");
        }
        SetText(message, Session.JoinShown ? Session.JoinPendingText : Message());
    }

    internal static string Message()
    {
        if (Session.HostReload) return Session.HostReloadText;
        if (notice.Length > 0) return notice;
        if (Lobby.Error.Length > 0) return Lobby.Error;
        if (Session.Notice.Length > 0) return Session.Notice;
        string block = Session.JoinBlock();
        if (block.Length > 0) return block;
        string waiting = Session.AutoJoinText;
        if (waiting.Length > 0) return waiting;
        return Hint();
    }

    private static string Hint()
    {
        switch (Lobby.Status)
        {
            case LobbyStatus.Hosting:
                return HostHint;
            case LobbyStatus.Joined:
                return GuestHint;
            case LobbyStatus.Pending:
                return PendingHint;
            default:
                return OfflineHint;
        }
    }
}
