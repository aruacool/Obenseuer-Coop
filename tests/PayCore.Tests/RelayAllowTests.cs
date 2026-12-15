using System;

internal static class RelayAllowTests
{
    public static void Run()
    {
        Assert(RelayAllow.SafeCall(new[] { "Animator", "Behaviour", "Component", "Object" }, "SetTrigger"), "an animator trigger was refused");
        Assert(RelayAllow.SafeCall(new[] { "GameObject", "Object" }, "SetActive"), "turning an object on or off was refused");
        Assert(RelayAllow.SafeCall(new[] { "MeshRenderer", "Renderer", "Component", "Object" }, "set_enabled"), "a renderer was refused");
        Assert(RelayAllow.SafeCall(new[] { "ToiletFlushSound", "MonoBehaviour", "Behaviour" }, "Play"), "a sound component was refused");
        Assert(RelayAllow.SafeCall(new[] { "RelayTimer", "Relay", "MonoBehaviour" }, "StartTimer"), "a timer relay was refused");
        Assert(RelayAllow.SafeCall(new[] { "SetAnimatorValue", "MonoBehaviour", "Behaviour" }, "SetBoolToTrue"), "an animator value wrapper was refused");

        Assert(!RelayAllow.SafeCall(new[] { "RelayGoToPrison", "Relay", "MonoBehaviour" }, "triggerOutputs"), "sending the host to prison was allowed");
        Assert(!RelayAllow.SafeCall(new[] { "RelayLookAt", "Relay", "MonoBehaviour" }, "triggerOutputs"), "turning the host's camera was allowed");
        Assert(!RelayAllow.SafeCall(new[] { "RelayStartSelection", "Relay", "MonoBehaviour" }, "triggerOutputs"), "opening a selection on the host was allowed");
        Assert(!RelayAllow.SafeCall(new[] { "Changelevel", "MonoBehaviour" }, "ChangeLevel"), "a level change was allowed");
        Assert(!RelayAllow.SafeCall(new[] { "PlayerEffects", "MonoBehaviour" }, "AddEffect"), "an unknown component was allowed");
        Assert(!RelayAllow.SafeCall(new string[0], "x"), "a call without a target was allowed");

        Assert(RelayAllow.OwnScreenCall(new[] { "Elevator", "MonoBehaviour" }, "Call"), "an elevator button was refused");
        Assert(RelayAllow.OwnScreenCall(new[] { "InteractableTalk", "Interactable" }, "Interact"), "a doorphone was refused");
        Assert(RelayAllow.OwnScreenCall(new[] { "ChangeDialogueVariableValue", "MonoBehaviour" }, "ChangeValueInt"), "a doorphone's apartment choice was refused");
        Assert(!RelayAllow.OwnScreenCall(new[] { "Elevator", "MonoBehaviour" }, "TogglePower"), "another elevator call was allowed");
        Assert(!RelayAllow.OwnScreenCall(new[] { "Door", "Interactable" }, "Unlock"), "an unshared panel call was allowed");
        Assert(!RelayAllow.OwnScreenCall(null, "Call"), "a panel call without a target was allowed");

        Assert(RelayAllow.Follows(new[] { "Relay", "MonoBehaviour" }, "triggerOutputs"), "a chained relay was not followed");
        Assert(!RelayAllow.Follows(new[] { "Animator" }, "triggerOutputs"), "a non-relay was followed");
        Assert(!RelayAllow.Follows(new[] { "RelayGoToPrison", "Relay", "MonoBehaviour" }, "triggerOutputs"), "a prison relay was followed instead of refused");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
