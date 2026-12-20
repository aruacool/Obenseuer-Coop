using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using FullSerializer;
using HarmonyLib;
using ObenseuerCore;

// One saved object's record, taken live with the game's own save code: the object's Data as compact JSON, the same
// shape the area file holds for it. Most classes save in OnSavingGame (the framework's SaveData.Capture); a few save
// in another step (save-record inventory), and those run that step with the game's temporary save lists swapped for
// empty ones, which are put back afterwards.
internal static class RecordCapture
{
    private const string Default = "OnSavingGame";
    private static readonly string[][] Steps =
    {
        new[] { "DestructibleList", "OnSavingGameDestructibleList" },
        new[] { "FurniturePlaceable", "OnSavingGameLatePrimary" },
        new[] { "TenementUpgradeCleanupArea", "OnSavingGameLatePrimary" },
        new[] { "FurnitureManager", "OnSavingGameTertiary" },
        new[] { "GrowingSpot", "OnSavingGameTertiary" },
    };

    private static readonly Dictionary<string, MethodInfo> stepMethods = new Dictionary<string, MethodInfo>();
    private static readonly HashSet<string> failed = new HashSet<string>();
    private static FieldInfo levelField;
    private static FieldInfo globalField;
    private static FieldInfo guidField;
    private static Type headerType;
    private static bool resolved;

    public static string StepOf(Type type)
    {
        for (Type t = type; t != null && t != typeof(object); t = t.BaseType)
        {
            for (int i = 0; i < Steps.Length; i++) if (t.Name == Steps[i][0]) return Steps[i][1];
        }
        return Default;
    }

    public static string Capture(SavableScript script, out string guid)
    {
        return Capture(script, out guid, false);
    }

    // force: also while the game saves (the census compares captures taken as a save starts with the file it writes).
    public static string Capture(SavableScript script, out string guid, bool force)
    {
        guid = null;
        if (script == null) return null;
        try
        {
            guid = SaveController.GetObjectGUID(script);
            if (string.IsNullOrEmpty(guid)) return null;
            if (!force && (SaveData.Busy || SaveController.Loading)) return null;
            string step = StepOf(script.GetType());
            string header = step == Default && !force ? SaveData.Capture(script) : CaptureStep(script, guid, step);
            return DataOf(header);
        }
        catch (Exception e)
        {
            Fail(script, e.GetBaseException().Message);
            return null;
        }
    }

    private static string CaptureStep(SavableScript script, string guid, string step)
    {
        if (!Resolve()) return null;
        MethodInfo method = StepMethod(script.GetType(), step);
        if (method == null)
        {
            Fail(script, "it has no " + step);
            return null;
        }
        object level = levelField.GetValue(null);
        object global = globalField.GetValue(null);
        IList freshLevel = (IList)Activator.CreateInstance(levelField.FieldType);
        IList freshGlobal = (IList)Activator.CreateInstance(globalField.FieldType);
        levelField.SetValue(null, freshLevel);
        globalField.SetValue(null, freshGlobal);
        try
        {
            method.Invoke(script, null);
            object entry = Find(freshLevel, guid) ?? Find(freshGlobal, guid);
            return entry == null ? null : SaveController.Serialize(headerType, entry);
        }
        finally
        {
            levelField.SetValue(null, level);
            globalField.SetValue(null, global);
        }
    }

    private static object Find(IList entries, string guid)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            object entry = entries[i];
            if (entry != null && (guidField.GetValue(entry) as string) == guid) return entry;
        }
        return null;
    }

    // The Data of a serialized ObjectDataHeader, printed the way the save file prints it.
    private static string DataOf(string header)
    {
        if (string.IsNullOrEmpty(header)) return null;
        fsData root = fsJsonParser.Parse(header);
        fsData data;
        if (root == null || !root.IsDictionary || !root.AsDictionary.TryGetValue("Data", out data) || data == null) return null;
        return fsJsonPrinter.CompressedJson(data);
    }

    private static MethodInfo StepMethod(Type type, string step)
    {
        string key = type.FullName + "::" + step;
        MethodInfo method;
        if (stepMethods.TryGetValue(key, out method)) return method;
        method = AccessTools.Method(type, step, Type.EmptyTypes);
        stepMethods[key] = method;
        return method;
    }

    private static bool Resolve()
    {
        if (resolved) return headerType != null && levelField != null && globalField != null && guidField != null;
        resolved = true;
        levelField = AccessTools.Field(typeof(SaveController), "tempSavedata_Level");
        globalField = AccessTools.Field(typeof(SaveController), "tempSavedata_Global");
        headerType = AccessTools.Inner(typeof(SaveController), "ObjectDataHeader");
        guidField = headerType == null ? null : AccessTools.Field(headerType, "GUID");
        bool ok = headerType != null && levelField != null && globalField != null && guidField != null;
        if (!ok) CoopLog.Once("RecordCapture.resolve", "coop: the game's temporary save lists could not be found, record capture is off for classes that save outside OnSavingGame");
        return ok;
    }

    private static void Fail(SavableScript script, string why)
    {
        string name = script == null ? "?" : script.GetType().Name;
        if (!failed.Add(name)) return;
        CoopLog.Log.Info("coop: a record of " + name + " could not be captured: " + why);
    }
}
