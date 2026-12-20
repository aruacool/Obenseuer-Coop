// Pure: what a press of the leave key does. Inside a world one press only arms the leave and a second press within
// Window seconds leaves; a press while a travel invite is open belongs to the invite ("F7 go"), never to the leave.
// On 12-12 a host pressed F7 about two seconds after inviting a guest (F6) and the lobby closed under the guest.
internal static class LeaveConfirm
{
    internal const float Window = 4f;

    internal enum Result
    {
        Leave,
        Arm,
        Ignore
    }

    private static float armedAt = -1000f;

    internal static Result Press(float now, bool inWorld, bool invitePending)
    {
        if (invitePending)
        {
            armedAt = -1000f;
            return Result.Ignore;
        }
        if (!inWorld)
        {
            armedAt = -1000f;
            return Result.Leave;
        }
        if (now - armedAt <= Window && now >= armedAt)
        {
            armedAt = -1000f;
            return Result.Leave;
        }
        armedAt = now;
        return Result.Arm;
    }

    internal static void Reset()
    {
        armedAt = -1000f;
    }
}
