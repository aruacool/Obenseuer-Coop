using System;

// Which calls a relay may make when the host presses it for a guest. Only calls that change the shared world's look
// and sound (animations, sounds, lights, objects on or off, doors) are allowed; anything that could reach the host's
// own player (a level change, prison, the camera, a selection screen, an unknown component) keeps the relay refused.
// A chain is the target's type name followed by its base type names.
internal static class RelayAllow
{
    private static readonly string[] Blocked =
    {
        "RelayGoToPrison", "RelayLookAt", "RelayLookProgress", "RelayStartSelection"
    };

    private static readonly string[] Allowed =
    {
        "GameObject", "Transform", "Animator", "Animation", "AudioSource", "Renderer", "Collider", "Rigidbody",
        "Light", "LightTurnOffOn", "ParticleSystem", "Door", "Relay", "InteractableRelay",
        // SetAnimatorValue only sets Animator bools, floats and triggers (refused in the Kolhola hotel, 12-12)
        "SetAnimatorValue"
    };

    private static readonly string[] AllowedWords = { "Sound", "Audio" };

    public static bool SafeCall(string[] chain, string method)
    {
        if (chain == null || chain.Length == 0 || string.IsNullOrEmpty(method)) return false;
        for (int i = 0; i < chain.Length; i++) if (Array.IndexOf(Blocked, chain[i]) >= 0) return false;
        for (int i = 0; i < chain.Length; i++)
        {
            string name = chain[i];
            if (name == null) continue;
            if (Array.IndexOf(Allowed, name) >= 0) return true;
            for (int w = 0; w < AllowedWords.Length; w++) if (name.IndexOf(AllowedWords[w], StringComparison.Ordinal) >= 0) return true;
        }
        return false;
    }

    // What a selection panel may call when a guest presses it on its own screen: each of these already reaches the
    // others by itself (the elevator asks the area's authority, a doorphone starts this player's own talk).
    public static bool OwnScreenCall(string[] chain, string method)
    {
        if (chain == null || string.IsNullOrEmpty(method)) return false;
        if (Array.IndexOf(chain, "Elevator") >= 0) return method == "Call";
        if (Array.IndexOf(chain, "InteractableTalk") >= 0) return method == "Interact";
        return Array.IndexOf(chain, "ChangeDialogueVariableValue") >= 0;
    }

    // A call that fires another relay: its outputs are checked too.
    public static bool Follows(string[] chain, string method)
    {
        if (chain == null || method != "triggerOutputs") return false;
        for (int i = 0; i < chain.Length; i++) if (Array.IndexOf(Blocked, chain[i]) >= 0) return false;
        return Array.IndexOf(chain, "Relay") >= 0;
    }
}
