using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// The dancer's own view. The game has a third person it never uses: it is switched off, and its zoom goes straight up.
// Its switch itself still works (it shows the player's body), and it happens when the camera's distance passes half a
// metre. So the distance is set here, the game's own camera placement is off meanwhile, and the camera is put behind
// the player, in front of any wall.
internal static class EmoteView
{
    private const float Back = 2.7f;
    // Below the eyes: the dancer squats, and would be in the lower edge of the picture otherwise.
    private const float Down = 0.3f;
    private const float Radius = 0.2f;
    private const float Nearest = 0.6f;
    private const float Speed = 8f;
    private static readonly FieldInfo Distance = AccessTools.Field(typeof(ThirdPersonCameraCollision), "distance");
    private static readonly FieldInfo Placement = AccessTools.Field(typeof(ThirdPersonCameraCollision), "disableCollisionUpdate");
    private static readonly List<Renderer> hidden = new List<Renderer>();
    private static readonly RaycastHit[] hits = new RaycastHit[16];
    private static ThirdPersonCameraCollision cam;
    private static Vector3 placeBefore;
    private static bool offBefore;
    private static bool saved;
    private static float back;
    // The dancer as the others see them: the game's own body is a plain man, whoever the player chose to be.
    internal const ulong Self = ulong.MaxValue;
    private static float facing;
    private static bool stoppedUse, hidCrosshair, dressed;
    private static readonly FieldInfo CrosshairPicture = AccessTools.Field(typeof(Crosshair), "crosshair");
    private static readonly List<Renderer> found = new List<Renderer>();

    internal static bool Begin()
    {
        Forget();
        ThirdPersonCameraCollision c = ThirdPersonCameraCollision.instance;
        if (c == null || c.transform.parent == null || !c.firstperson || Distance == null || Placement == null) return false;
        cam = c;
        placeBefore = c.transform.localPosition;
        offBefore = (bool)Placement.GetValue(c);
        back = 0f;
        facing = c.transform.eulerAngles.y;
        Set(Back, true);
        StopUse();
        ShowDouble();
        HideBody();
        return true;
    }

    internal static void End()
    {
        if (cam != null)
        {
            Set(0f, offBefore);
            cam.transform.localPosition = placeBefore;
        }
        for (int i = 0; i < hidden.Count; i++) if (hidden[i] != null) hidden[i].enabled = true;
        if (stoppedUse && InteractObjects.instance != null && !InteractableChair.PlayerIsSitting) InteractObjects.instance.EndableInteracting();
        if (hidCrosshair && Crosshair.instance != null) Crosshair.instance.ShowCrosshair();
        Forget();
    }

    // The scene and its camera are gone.
    internal static void Forget()
    {
        cam = null;
        hidden.Clear();
        stoppedUse = hidCrosshair = dressed = false;
        Puppet.Remove(Self);
    }

    // The dancing figure, null until it is there.
    internal static Animator Double
    {
        get { return cam == null ? null : Puppet.AnimOf(Self); }
    }

    internal static bool Active
    {
        get { return cam != null; }
    }

    internal static void ShowDouble()
    {
        Transform player = GameRefs.LocalPlayer;
        if (cam == null || player == null) return;
        Puppet.Target(Self, "", player.position, facing);
        string look = dressed ? null : AppearanceSync.Local();
        if (look != null)
        {
            Puppet.SetLook(Self, look);
            dressed = true;
        }
        Puppet.SetVisible(Self, true);
    }

    // Away from the body the crosshair points at nothing the player means: no prompts, nothing to use, no crosshair.
    private static void StopUse()
    {
        InteractObjects use = InteractObjects.instance;
        if (use != null)
        {
            use.HideThings();
            if (InteractableList.instance != null) InteractableList.instance.SetListVisibility(false);
            use.DisableInteracting();
            stoppedUse = true;
        }
        Crosshair mark = Crosshair.instance;
        GameObject shown = mark == null || CrosshairPicture == null ? null : CrosshairPicture.GetValue(mark) as GameObject;
        if (shown == null || !shown.activeSelf) return;
        mark.HideCrosshair();
        hidCrosshair = true;
    }

    internal static void Place()
    {
        if (cam == null) return;
        try
        {
            HideBody();
            Transform pivot = cam.transform.parent;
            Vector3 away = cam.transform.localRotation * new Vector3(0f, -Down, -Back);
            Vector3 dir = pivot.TransformDirection(away).normalized;
            float length = away.magnitude, free = length;
            Transform self = GameRefs.LocalPlayer;
            int n = Physics.SphereCastNonAlloc(pivot.position, Radius, dir, hits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Transform t = hits[i].transform;
                if (t == null || hits[i].distance <= 0f || (self != null && (t == self || t.IsChildOf(self) || self.IsChildOf(t))) || t.IsChildOf(pivot)) continue;
                free = Mathf.Min(free, hits[i].distance);
            }
            free = Mathf.Max(Nearest, free);
            // Out slowly, in at once, so a wall is never between the camera and the dancer.
            back = Mathf.Min(free, Mathf.Lerp(back, length, 1f - Mathf.Exp(-Speed * Time.unscaledDeltaTime)));
            cam.transform.localPosition = away / length * back;
        }
        catch (Exception e)
        {
            CoopLog.Once("EmoteView.Place", e);
            End();
        }
    }

    // The first-person hands hang on the camera and would be held up in front of it, the game's own body stands where the
    // dancer is, and its copy of a held item floats at its head. Every frame: the game shows some of them again.
    private static void HideBody()
    {
        if (FirstPersonHands.instance != null) Hide(FirstPersonHands.instance.gameObject);
        Hide(GameRefs.LocalRig);
        PlayerHandItems items = PlayerHandItems.instance;
        if (items == null) return;
        if (items.righthandItem != null) Hide(items.righthandItem.objectThirdPerson);
        if (items.lefthandItem != null) Hide(items.lefthandItem.objectThirdPerson);
    }

    private static void Hide(GameObject what)
    {
        if (what == null) return;
        what.GetComponentsInChildren(false, found);
        foreach (Renderer r in found)
        {
            if (!r.enabled) continue;
            r.enabled = false;
            if (!hidden.Contains(r)) hidden.Add(r);
        }
    }

    private static void Set(float distance, bool placementOff)
    {
        Distance.SetValue(cam, distance);
        Placement.SetValue(cam, placementOff);
    }

    // The game saves these values, and a save goes to other players too: one made during the dance gets first person.
    internal static void SaveBegin()
    {
        if (cam == null) return;
        saved = cam.firstperson;
        Set(0f, offBefore);
        cam.firstperson = true;
    }

    internal static void SaveEnd()
    {
        if (cam == null) return;
        Set(Back, true);
        cam.firstperson = saved;
    }
}
