using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;

internal static partial class InteractableSync
{
    private const string GuestRefusal = "That cannot be used by a guest yet";
    private static Type buttonType;
    private static Type lanternType;
    private static Type relayType;
    private static FieldInfo buttonRequiredItemField;
    private static FieldInfo buttonRequiredTaskField;
    private static FieldInfo buttonAutoUnpressField;
    private static FieldInfo lanternCandleField;
    private static FieldInfo relayItemsField;
    private static FieldInfo relayTaskField;
    private static FieldInfo itemIdField;

    internal static void Guard()
    {
        buttonType = TypeOf("Button");
        lanternType = TypeOf("Lantern");
        relayType = TypeOf("InteractableRelay");
        buttonRequiredItemField = Field(buttonType, "Button", "requiredItem");
        buttonRequiredTaskField = Field(buttonType, "Button", "requiredTaskItem");
        buttonAutoUnpressField = Field(buttonType, "Button", "AutoUnpressTime");
        lanternCandleField = Field(lanternType, "Lantern", "candleItem");
        relayItemsField = Field(relayType, "InteractableRelay", "requiredItems");
        relayTaskField = Field(relayType, "InteractableRelay", "requiredTaskItem");
        Type referenceType = buttonRequiredItemField == null ? null : buttonRequiredItemField.FieldType;
        itemIdField = Field(referenceType, "ItemReference", "ID");
        int missing = 0;
        if (buttonRequiredItemField == null) missing++;
        if (buttonRequiredTaskField == null) missing++;
        if (buttonAutoUnpressField == null) missing++;
        if (lanternCandleField == null) missing++;
        if (relayItemsField == null) missing++;
        if (relayTaskField == null) missing++;
        if (itemIdField == null) missing++;
        CoopLog.Log.Info("coop: interactable guest checks resolved, " + missing + " of 7 fields could not be read");
    }

    private static Type TypeOf(string name)
    {
        Type type;
        return resolved.TryGetValue(name, out type) ? type : null;
    }

    private static FieldInfo Field(Type owner, string ownerName, string name)
    {
        string site = "InteractableSync.field." + ownerName + "." + name;
        if (owner == null)
        {
            CoopLog.Once(site, "coop: the type " + ownerName + " is not there, the check that reads " + name + " is off and such objects are refused for a guest");
            return null;
        }
        try
        {
            FieldInfo field = AccessTools.Field(owner, name);
            if (field == null) CoopLog.Once(site, "coop: " + ownerName + " has no field " + name + ", the check that reads it is off and such objects are refused for a guest");
            return field;
        }
        catch (Exception e)
        {
            CoopLog.Once(site, e);
            return null;
        }
    }

    // The first call in the relay's chain that is not on RelayAllow's list, as "Type.Method", or null when every call
    // only changes how the world looks or sounds.
    private static string RelayBlocker(Interactable target)
    {
        FieldInfo start = AccessTools.Field(target.GetType(), "onInteract");
        if (start == null) return "an unknown relay layout";
        HashSet<object> seen = new HashSet<object>();
        int budget = 64;
        return RelayBlockerOf(start.GetValue(target) as UnityEngine.Object, seen, 0, ref budget, false);
    }

    // predict: the stricter judgement for a press a guest runs on its own game first (InteractableSync.Predict): a talk
    // or a door there would also go through its own sync, on top of the host's run of the same press.
    private static string RelayBlockerOf(UnityEngine.Object relay, HashSet<object> seen, int depth, ref int budget, bool predict)
    {
        if (relay == null || seen.Contains(relay)) return null;
        if (depth > 6) return "a relay chain deeper than 6";
        seen.Add(relay);
        FieldInfo outputsField = AccessTools.Field(relay.GetType(), "outputs");
        if (outputsField == null) return "a relay without outputs (" + relay.GetType().Name + ")";
        return OutputsBlockerOf(outputsField.GetValue(relay) as System.Collections.IEnumerable, seen, depth, ref budget, true, predict);
    }

    // The same judgement for a list of outputs held directly by an interactable (InteractableMoney.onPurchase).
    internal static string OutputsBlocker(System.Collections.IEnumerable outputs)
    {
        HashSet<object> seen = new HashSet<object>();
        int budget = 64;
        return OutputsBlockerOf(outputs, seen, 0, ref budget, false, false);
    }

    internal static string PredictBlocker(System.Collections.IEnumerable outputs)
    {
        HashSet<object> seen = new HashSet<object>();
        int budget = 64;
        return OutputsBlockerOf(outputs, seen, 0, ref budget, false, true);
    }

    internal static string PredictRelayBlocker(UnityEngine.Object relay)
    {
        HashSet<object> seen = new HashSet<object>();
        int budget = 64;
        return RelayBlockerOf(relay, seen, 0, ref budget, true);
    }

    private static string OutputsBlockerOf(System.Collections.IEnumerable outputs, HashSet<object> seen, int depth, ref int budget, bool talks, bool predict)
    {
        if (outputs == null) return null;
        foreach (object output in outputs)
        {
            if (output == null) continue;
            // An output's outputCustomEvent is a plain object naming a call in its onTrigger string, not a UnityEvent,
            // so the loop below never sees it. A predicted press must not make a call that nothing here judged.
            if (predict)
            {
                FieldInfo customField = AccessTools.Field(output.GetType(), "outputCustomEvent");
                object custom = customField == null ? null : customField.GetValue(output);
                FieldInfo nameField = custom == null ? null : AccessTools.Field(custom.GetType(), "onTrigger");
                string customCall = nameField == null ? null : nameField.GetValue(custom) as string;
                if (!string.IsNullOrEmpty(customCall)) return "a custom event call (" + customCall + ")";
            }
            foreach (string name in new string[] { "OnTrigger", "outputCustomEvent" })
            {
                FieldInfo eventField = AccessTools.Field(output.GetType(), name);
                UnityEngine.Events.UnityEventBase evt = eventField == null ? null : eventField.GetValue(output) as UnityEngine.Events.UnityEventBase;
                if (evt == null) continue;
                int count = evt.GetPersistentEventCount();
                for (int i = 0; i < count; i++)
                {
                    if (--budget < 0) return "more than 64 calls";
                    UnityEngine.Object callee = evt.GetPersistentTarget(i);
                    string method = evt.GetPersistentMethodName(i);
                    if (callee == null || string.IsNullOrEmpty(method)) continue;
                    // A talk goes to the player who pressed, not to the one who presses for them (TalkErrand).
                    if (predict && TalkErrand.StartsTalk(callee, method)) return "a talk (" + callee.GetType().Name + "." + method + ")";
                    if (talks && TalkErrand.StartsTalk(callee, method)) continue;
                    string[] chain = ChainOf(callee.GetType());
                    if (predict && Array.IndexOf(chain, "Door") >= 0) return "Door." + method;
                    if (RelayAllow.Follows(chain, method))
                    {
                        string inner = RelayBlockerOf(callee, seen, depth + 1, ref budget, predict);
                        if (inner != null) return inner;
                        continue;
                    }
                    if (!RelayAllow.SafeCall(chain, method)) return chain[0] + "." + method;
                }
            }
        }
        return null;
    }

    private static string[] ChainOf(Type type)
    {
        List<string> names = new List<string>();
        for (Type t = type; t != null && t != typeof(object); t = t.BaseType) names.Add(t.Name);
        return names.ToArray();
    }

    private static bool HasEntries(object value)
    {
        if (value == null) return false;
        System.Collections.ICollection collection = value as System.Collections.ICollection;
        if (collection != null) return collection.Count > 0;
        System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
        if (items == null) return true;
        foreach (object item in items) if (item != null) return true;
        return false;
    }

    private static bool Present(object value)
    {
        UnityEngine.Object unity = value as UnityEngine.Object;
        if (unity != null) return true;
        return value != null && !(value is UnityEngine.Object);
    }

    private static object Read(FieldInfo field, object target)
    {
        return field == null || target == null ? null : field.GetValue(target);
    }

    private static bool IsOf(Type type, string name, Interactable target)
    {
        if (type != null) return type.IsInstanceOfType(target);
        return Of(target, new string[] { name });
    }

    internal static bool Shareable(Interactable target)
    {
        if (target == null) return false;
        if (!Of(target, Allow)) return false;
        try
        {
            return !target.IsInteractDisabled();
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.Shareable", e);
            return false;
        }
    }

    // Presses that change nothing anywhere run on the pressing machine without asking: an upgrade with no switch
    // (Passive) only flashes the use text.
    internal static bool LocalOnly(Interactable target)
    {
        CraftingUpgrade upgrade = target as CraftingUpgrade;
        if (upgrade != null && upgrade.Passive) return true;
        // A sauna's stove and bucket: the guest's own game asks the host (SaunaGuest), with its own firewood.
        if (SaunaHooks.InSaunaGroup(target.transform)) return true;
        // A slot machine's buttons belong to the copy each player plays alone.
        return target.GetComponentInParent<SlotMachineGameplay>() != null;
    }

    internal static string GuestReason(Interactable target)
    {
        if (target == null) return null;
        try
        {
            if (IsOf(relayType, "InteractableRelay", target))
            {
                // The host presses it for the guest, so only a relay that checks or takes items would use the
                // wrong inventory. Plain ones (a toilet lid, a light switch) are fine.
                if (relayItemsField == null || relayTaskField == null || HasEntries(Read(relayItemsField, target)) || Present(Read(relayTaskField, target)))
                {
                    CoopLog.Once("InteractableSync.relay.guest", "coop: an interactable relay that requires items was refused for a guest");
                    return GuestRefusal;
                }
                string blocker = RelayBlocker(target);
                if (blocker != null)
                {
                    CoopLog.Once("InteractableSync.relay.call." + blocker, "coop: a relay was refused for a guest because it calls " + blocker);
                    return GuestRefusal;
                }
                return null;
            }
            if (IsOf(lanternType, "Lantern", target))
            {
                if (lanternCandleField == null || Read(lanternCandleField, target) != null) return GuestRefusal;
                return null;
            }
            if (IsOf(buttonType, "Button", target))
            {
                if (buttonRequiredItemField == null) return GuestRefusal;
                object required = Read(buttonRequiredItemField, target);
                if (required != null)
                {
                    int id = IdOf(required);
                    if (id != -1 && id != 0) return GuestRefusal;
                }
                if (buttonRequiredTaskField == null || Read(buttonRequiredTaskField, target) != null) return GuestRefusal;
                return null;
            }
            BreakableLock breakable = target as BreakableLock;
            if (breakable != null && breakable.Locked) return GuestRefusal;
            return null;
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.GuestReason", e);
            return GuestRefusal;
        }
    }

    internal static int IdOf(object reference)
    {
        if (reference == null) return -1;
        if (itemIdField == null) return 1;
        try
        {
            object value = itemIdField.GetValue(reference);
            return value is int ? (int)value : 1;
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.ItemReference.ID", e);
            return 1;
        }
    }

    internal static float AutoUnpressOf(Interactable target)
    {
        if (target == null || buttonType == null || !buttonType.IsInstanceOfType(target)) return 0f;
        if (buttonAutoUnpressField == null) return 0f;
        try
        {
            object value = buttonAutoUnpressField.GetValue(target);
            return value is float ? (float)value : 0f;
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.AutoUnpressTime", e);
            return 0f;
        }
    }
}
