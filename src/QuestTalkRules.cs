// Does a quest step reached from a talk make it a group quest talk? Pure.
internal static class QuestTalkRules
{
    // taskKnown: the group has the task at all. setsActive: the step sets the task to Active.
    public static bool Counts(bool taskKnown, bool taskActive, bool taskDone, bool createNewTask, bool setsActive)
    {
        if (taskDone) return false;
        if (taskActive) return true;
        if (createNewTask && !taskKnown) return true;
        return setsActive;
    }
}
