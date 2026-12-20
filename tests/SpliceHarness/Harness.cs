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

        // dtail.12: bags, relationships, mail, bills, debt, map and payments are the guest's own.
        string full = "{\"SaveName\":\"Profile\",\"Data\":[{\"GUID\":\"Inventory\",\"Data\":{}},{\"GUID\":\"Backpack\",\"Data\":{}},{\"GUID\":\"MapController\",\"Data\":{}},{\"GUID\":\"PlayerSubscriptionsController\",\"Data\":{}}]}";
        MethodInfo isProfile = t.GetMethod("IsProfile", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        object[] pargs = { B(full), null };
        Check((bool)isProfile.Invoke(null, pargs), "G1: a record holding bags, map and payments is accepted (" + pargs[1] + ")");
        MethodInfo removeFor = t.GetMethod("RemoveSetFor", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        Check(removeFor != null, "G2: RemoveSetFor exists");
        if (removeFor != null)
        {
            ISet<string> withSeeds = (ISet<string>)removeFor.Invoke(null, new object[] { B(full) });
            ISet<string> old = (ISet<string>)removeFor.Invoke(null, new object[] { B(profile) });
            ISet<string> none = (ISet<string>)removeFor.Invoke(null, new object[] { null });
            Check(withSeeds.Contains("MapController") && withSeeds.Contains("PlayerSubscriptionsController"), "G2: a record with map and payments replaces the host's copy");
            Check(!old.Contains("MapController") && !old.Contains("PlayerSubscriptionsController"), "G2: a record without them keeps the host's map and payments");
            Check(!none.Contains("MapController"), "G2: a new guest starts from the host's map");
            string[] own = { "Backpack", "Rucksack", "CoolerBag", "Relationships", "MailSystem", "Invoices", "LegalServices", "Inventory" };
            bool all = true;
            foreach (string g in own) all = all && none.Contains(g) && old.Contains(g) && withSeeds.Contains(g);
            Check(all, "G3: bags, relationships, mail, bills and debt never come from the host's copy");
        }
        string host2 = "{\"Data\":[{\"GUID\":\"Backpack\",\"Data\":{\"items\":[1]}},{\"GUID\":\"MapController\",\"Data\":{\"m\":1}},{\"GUID\":\"TimeOfDayAzure\",\"Data\":{}}]}";
        if (removeFor != null)
        {
            ISet<string> fresh = (ISet<string>)removeFor.Invoke(null, new object[] { null });
            ok = Splice(host2, new List<string>(fresh).ToArray(), null, out result, out error);
            Check(ok && result != null && !result.Contains("\"Backpack\"") && result.Contains("\"MapController\""), "G2/G3: a new guest gets no host bag and the host's map (" + error + ")");
        }

        Records(Assembly.LoadFrom(argv[0]).GetType("AreaRecords"));

        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAILED");
        return fails == 0 ? 0 : 1;
    }

    // AreaRecords: one saved object's record of an area file, its canonical hash, and patching records in place.
    static Type r;
    static object R(string name, params object[] args)
    {
        foreach (MethodInfo m in r.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            if (m.Name == name && m.GetParameters().Length == args.Length) return m.Invoke(null, args);
        throw new MissingMethodException("AreaRecords." + name);
    }
    static List<KeyValuePair<string, string>> Read(string doc, out string error)
    {
        object[] args = { B(doc), null, null };
        bool ok = (bool)R("Read", args);
        error = (string)args[2];
        return ok ? (List<KeyValuePair<string, string>>)args[1] : null;
    }
    static string Json(List<KeyValuePair<string, string>> records, string guid)
    {
        if (records == null) return null;
        foreach (KeyValuePair<string, string> pair in records) if (pair.Key == guid) return pair.Value;
        return null;
    }
    static Dictionary<string, string> Manifest(string doc) { return (Dictionary<string, string>)R("Manifest", B(doc)); }
    static string HashOf(string record) { return (string)R("Hash", (string)R("CanonicalOf", record)); }
    static string Patch(string doc, string[][] upserts, string[] removals, out string error)
    {
        List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
        foreach (string[] u in upserts) list.Add(new KeyValuePair<string, string>(u[0], u[1]));
        object[] args = { B(doc), list, new List<string>(removals), null, null };
        bool ok = (bool)R("Patch", args);
        error = (string)args[4];
        return ok ? S((byte[])args[3]) : null;
    }
    static string Get(Dictionary<string, string> map, string key) { string v; return map != null && map.TryGetValue(key, out v) ? v : null; }

    static void Records(Type type)
    {
        r = type;
        Check(r != null, "AreaRecords exists");
        if (r == null) return;
        string error;
        const string head = "{\"SaveName\":\"Autosave\",\"LevelName\":\"Mines\",\"NewlevelEntrypoint\":\"NONE\",\"CharacterName\":\"W\",\"Date\":\"d\",\"ApplicationVersion\":\"0.5.19\",";
        string area = head + "\"Data\":[" +
            "{\"GUID\":\"A\",\"Data\":{\"$type\":\"X\",\"v\":1,\"obj\":{\"$id\":\"1\",\"n\":\"a\"}}}," +
            "{\"GUID\":\"B\",\"Data\":{\"$type\":\"Y\",\"items\":[{\"$id\":\"5\",\"name\":\"key\",\"inner\":{\"$id\":\"6\",\"w\":2}},{\"$ref\":\"1\"}]}}," +
            "{\"GUID\":\"C\",\"Data\":{\"$type\":\"Z\",\"held\":{\"$ref\":\"5\"},\"again\":{\"$ref\":\"5\"}}}," +
            "{\"GUID\":\"D\",\"Data\":{\"$ref\":\"6\"}}," +
            "{\"GUID\":\"E\",\"Data\":{\"$type\":\"W\",\"big\":{\"$id\":\"900\",\"q\":3}}}]}";

        List<KeyValuePair<string, string>> records = Read(area, out error);
        Check(records != null && records.Count == 5 && records[0].Key == "A" && records[4].Key == "E" && Json(records, "A").Contains("\"v\":1"), "ReadListsRecordsInOrder (" + error + ")");
        Check(Read("{\"Data\":", out error) == null && error != null, "a file that does not parse is refused with a reason");

        string a1 = "{\"a\":{\"$id\":\"7\",\"v\":1},\"b\":{\"$ref\":\"7\"}}";
        string a2 = "{\"a\":{\"$id\":\"412\",\"v\":1},\"b\":{\"$ref\":\"412\"}}";
        string a3 = "{\"a\":{\"$id\":\"7\",\"v\":2},\"b\":{\"$ref\":\"7\"}}";
        Check(HashOf(a1) == HashOf(a2) && HashOf(a1) != HashOf(a3) && HashOf(a1).Length == 16, "SameObjectDifferentIdsSameHash");

        string canonC = (string)R("Canonical", "C", B(area));
        Check(canonC != null && canonC.Contains("\"name\":\"key\"") && canonC.Contains("\"w\":2") && Pairs("{\"Data\":[{\"GUID\":\"C\",\"Data\":" + canonC + "}]}", out error), "OutwardRefIsCopiedIn (" + error + ")");
        Check(canonC != null && R("Hash", canonC).Equals(HashOf("{\"$type\":\"Z\",\"held\":{\"$id\":\"30\",\"name\":\"key\",\"inner\":{\"$id\":\"31\",\"w\":2}},\"again\":{\"$ref\":\"30\"}}")), "a record holding a copy hashes like the same object written out in full");
        string canonD = (string)R("Canonical", "D", B(area));
        Dictionary<string, string> before = Manifest(area);
        Check(canonD != null && canonD.Contains("\"w\":2") && !canonD.Contains("$ref") && Get(before, "D") != null, "TopLevelRefRecord is read and hashed as the referred object");

        string newB = "{\"$type\":\"Y\",\"items\":[{\"$id\":\"1\",\"name\":\"lamp\"}]}";
        string patched = Patch(area, new[] { new[] { "B", newB } }, new string[0], out error);
        List<KeyValuePair<string, string>> after = patched == null ? null : Read(patched, out error);
        Dictionary<string, string> m2 = patched == null ? null : Manifest(patched);
        Check(after != null && Json(after, "A") == Json(records, "A") && Json(after, "E") == Json(records, "E") && Get(m2, "B") == HashOf(newB), "UpsertReplacesOnlyTarget (" + error + ")");
        Check(after != null && Json(after, "B").Contains("\"$id\":\"901\"") && Pairs(patched, out error), "UpsertIdsDoNotCollide (" + error + ")");
        Check(after != null && Json(after, "C").Contains("\"name\":\"key\"") && Get(m2, "C") == Get(before, "C") && Get(m2, "D") == Get(before, "D") && Pairs(patched, out error), "ReplacingReferredRecordCopiesItOut (" + error + ")");
        Check(patched != null && patched.Substring(0, patched.IndexOf("\"Data\"")) == area.Substring(0, area.IndexOf("\"Data\"")), "HeaderUntouched");

        string removed = Patch(area, new string[0][], new[] { "B" }, out error);
        Dictionary<string, string> m3 = removed == null ? null : Manifest(removed);
        Check(m3 != null && m3.Count == 4 && Get(m3, "B") == null && Get(m3, "C") == Get(before, "C") && Get(m3, "D") == Get(before, "D") && Pairs(removed, out error), "RemoveDropsRecord (" + error + ")");

        string added = Patch(area, new[] { new[] { "F", "{\"$type\":\"Q\",\"o\":{\"$id\":\"1\"},\"p\":{\"$ref\":\"1\"}}" } }, new string[0], out error);
        List<KeyValuePair<string, string>> withF = added == null ? null : Read(added, out error);
        Check(withF != null && withF.Count == 6 && withF[5].Key == "F" && Pairs(added, out error), "a GUID not in the file is appended (" + error + ")");
        Check(Patch(area, new[] { new[] { "B", "{\"x\":{\"$ref\":\"77\"}}" } }, new string[0], out error) == null && error != null, "an upsert that refers outside itself is refused");
        Check(Patch(area, new[] { new[] { "../B", "{}" } }, new string[0], out error) == null && error != null, "an unsafe GUID is refused");
    }
}
