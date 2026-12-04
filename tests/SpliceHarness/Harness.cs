using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

// Out-of-game checks for GuestSplice (pure; CoopLog cannot start outside Unity, so SelfCheck is not called).
class Harness
{
    static Type t;
    static int fails;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) fails++;
    }

    static byte[] B(string s) { return Encoding.UTF8.GetBytes(s); }
    static string S(byte[] b) { return b == null ? null : Encoding.UTF8.GetString(b).TrimStart('\uFEFF'); }

    static bool Splice(string host, string[] remove, string profile, out string result, out string error)
    {
        MethodInfo m = t.GetMethod("Splice", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
            new[] { typeof(byte[]), typeof(ISet<string>), typeof(byte[]), typeof(byte[]).MakeByRefType(), typeof(string).MakeByRefType() }, null);
        object[] args = { B(host), new HashSet<string>(remove, StringComparer.Ordinal), profile == null ? null : B(profile), null, null };
        bool ok = (bool)m.Invoke(null, args);
        result = S((byte[])args[3]);
        error = (string)args[4];
        return ok;
    }

    static bool Pairs(string doc, out string error)
    {
        MethodInfo m = t.GetMethod("IdPairs", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        object[] args = { B(doc), null };
        bool ok = (bool)m.Invoke(null, args);
        error = (string)args[1];
        return ok;
    }

    static int Main(string[] argv)
    {
        t = Assembly.LoadFrom(argv[0]).GetType("GuestSplice");
        string result, error;

        // The host picked up a quest item: the quest tracker refers to the item in the host's inventory.
        string quest = "{\"SaveName\":\"Autosave\",\"Data\":[" +
            "{\"GUID\":\"Inventory\",\"Data\":{\"slot\":{\"$id\":\"1\",\"$type\":\"Item\",\"name\":\"key\",\"inner\":{\"$id\":\"3\",\"v\":1}},\"count\":2}}," +
            "{\"GUID\":\"TaskItemsManager\",\"Data\":{\"keys\":[{\"$ref\":\"1\"},{\"$ref\":\"1\"},{\"$ref\":\"3\"}],\"own\":{\"$id\":\"2\"}}}," +
            "{\"GUID\":\"TimeOfDayAzure\",\"Data\":{\"hour\":9}}]}";
        bool ok = Splice(quest, new[] { "Inventory" }, null, out result, out error);
        Check(ok, "a kept entry that refers into a removed entry is spliced (" + error + ")");
        Check(result != null && !result.Contains("\"GUID\":\"Inventory\""), "the removed entry is gone");
        Check(result != null && result.Contains("\"name\":\"key\""), "the kept entry holds its own copy of the referred object");
        Check(result != null && Pairs(result, out error), "every $ref in the result has its $id (" + error + ")");
        Check(result != null && result.IndexOf("\"$id\":\"1\"") >= 0 && result.IndexOf("\"$id\":\"1\"") < result.IndexOf("\"$ref\":\"1\""), "the copy comes before the other reference to it");
        Check(result != null && result.Split(new[] { "\"$id\":\"1\"" }, StringSplitOptions.None).Length == 2, "the referred object is copied once");

        // A copied object that itself refers to another object of the removed entry.
        string chain = "{\"Data\":[" +
            "{\"GUID\":\"Inventory\",\"Data\":{\"a\":{\"$id\":\"10\",\"next\":{\"$ref\":\"11\"}},\"b\":{\"$id\":\"11\",\"x\":5}}}," +
            "{\"GUID\":\"TaskItemsManager\",\"Data\":{\"keys\":[{\"$ref\":\"10\"}]}}]}";
        ok = Splice(chain, new[] { "Inventory" }, null, out result, out error);
        Check(ok && Pairs(result, out error), "a chain of references into the removed entry is copied whole (" + error + ")");

        // With the guest's profile spliced in, the copy keeps its id and the profile ids go above it.
        string profile = "{\"SaveName\":\"Profile\",\"Data\":[{\"GUID\":\"Inventory\",\"Data\":{\"slots\":[{\"$id\":\"1\"}],\"h\":{\"$ref\":\"1\"}}}]}";
        ok = Splice(quest, new[] { "Inventory" }, profile, out result, out error);
        Check(ok && Pairs(result, out error), "the guest profile splices next to the copied object with no id clash (" + error + ")");

        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAILED");
        return fails == 0 ? 0 : 1;
    }
}
