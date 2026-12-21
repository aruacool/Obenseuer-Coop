using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using BepInEx.Configuration;
using Newtonsoft.Json.Linq;
using ObenseuerCore;
using UnityEngine;
using UnityEngine.SceneManagement;

// Measuring build for live area copies: on the machine that runs the area (or alone), every saved object of the scene
// is captured round-robin within a small frame budget. Per class it records the capture cost, the size, how often the
// record changes with nobody near and with a player near, and which top-level fields change. As a save starts, 200
// random objects are captured, and once the save is written their hashes are compared with the file's. Output:
// BepInEx/coop-census/<area>.csv after every full pass, and "census:" log lines.
// NOT RUN since 0.13.3: some of the game's save steps change live objects (new ids for dropped items and furniture,
// entries dropped from lists), so capturing them during play is not safe. Do not call Install or Tick again.
internal static class RecordCensus
{
    private const double BudgetMs = 1.0;
    private const float NearMeters = 10f;
    private const int SaveSample = 200;
    private const float SaveReadDelay = 2f;
    private const int MaxFieldsListed = 6;

    private sealed class Stat
    {
        public int Captures;
        public int Objects;
        public int ObjectsThisPass;
        public double TotalMs;
        public double MaxMs;
        public long Bytes;
        public int ChangesAlone;
        public int ChangesNear;
        public readonly Dictionary<string, int> Fields = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    private static ConfigEntry<bool> enabled;
    private static readonly Dictionary<string, Stat> stats = new Dictionary<string, Stat>(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> lastHash = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> lastJson = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> classOf = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly System.Random random = new System.Random();
    private static SavableScript[] queue;
    private static int at;
    private static int pass;
    private static float countingSince;
    private static float passStartedAt;
    private static double passMs;
    private static int passChanges;
    private static string area;
    private static int sceneHandle = -1;
    private static bool installed;

    private static Dictionary<string, string> saveHashes;
    private static string saveArea;
    private static string saveFolder;
    private static DateTime saveStartedUtc;
    private static float saveReadAt = -1f;
    private static volatile string saveResult;

    public static void Install(ConfigFile config)
    {
        try
        {
            if (installed) return;
            enabled = config.Bind("Debug", "RecordCensus", true, "Measuring build for live area copies: captures every saved object of the area you run, in the background, and writes BepInEx/coop-census/<area>.csv plus census lines in the log. Turn it off if it costs frames.");
            SaveController.SavingStarted += OnSavingStarted;
            SaveController.SavingDone += OnSavingDone;
            installed = true;
            CoopLog.Log.Info("coop: record census " + (enabled.Value ? "on" : "off"));
        }
        catch (Exception e)
        {
            CoopLog.Once("RecordCensus.Install", e);
        }
    }

    private static bool Allowed
    {
        get
        {
            if (enabled == null || !enabled.Value || GameRefs.LocalPlayer == null) return false;
            if (SaveController.Loading || SaveData.Busy) return false;
            return !Session.IsInLobby || FreeRoam.IAmAuthority;
        }
    }

    public static void Tick()
    {
        try
        {
            string done = saveResult;
            if (done != null)
            {
                saveResult = null;
                CoopLog.Log.Info(done);
            }
            Scene scene = SceneManager.GetActiveScene();
            if (scene.handle != sceneHandle)
            {
                if (area != null && pass > 0) Write();
                Reset(scene);
            }
            if (saveReadAt >= 0f && Time.unscaledTime >= saveReadAt) CompareSave();
            if (!Allowed) return;
            if (queue == null || at >= queue.Length)
            {
                if (queue != null) EndPass();
                StartPass();
            }
            Stopwatch frame = Stopwatch.StartNew();
            while (at < queue.Length && frame.Elapsed.TotalMilliseconds < BudgetMs) Measure(queue[at++]);
        }
        catch (Exception e)
        {
            CoopLog.Once("RecordCensus.Tick", e);
        }
    }

    private static void Reset(Scene scene)
    {
        sceneHandle = scene.handle;
        area = scene.name;
        stats.Clear();
        lastHash.Clear();
        lastJson.Clear();
        classOf.Clear();
        queue = null;
        at = 0;
        pass = 0;
        countingSince = 0f;
    }

    private static void StartPass()
    {
        queue = UnityEngine.Object.FindObjectsByType<SavableScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        at = 0;
        passStartedAt = Time.unscaledTime;
        passMs = 0;
        passChanges = 0;
        foreach (Stat s in stats.Values) s.ObjectsThisPass = 0;
    }

    private static void EndPass()
    {
        pass++;
        if (pass == 1) countingSince = Time.unscaledTime;
        foreach (Stat s in stats.Values) s.Objects = s.ObjectsThisPass;
        Write();
        CoopLog.Log.Info(string.Format(CultureInfo.InvariantCulture, "census: {0} pass {1}: {2} objects, {3} classes, {4:F0} ms of capture over {5:F0} s, {6} changes",
            area, pass, queue.Length, stats.Count, passMs, Time.unscaledTime - passStartedAt, passChanges));
    }

    private static void Measure(SavableScript script)
    {
        if (script == null) return;
        Stopwatch one = Stopwatch.StartNew();
        string guid;
        string json = RecordCapture.Capture(script, out guid);
        double ms = one.Elapsed.TotalMilliseconds;
        passMs += ms;
        if (json == null || guid == null) return;
        string name = script.GetType().Name;
        Stat stat;
        if (!stats.TryGetValue(name, out stat)) stats[name] = stat = new Stat();
        stat.Captures++;
        stat.ObjectsThisPass++;
        stat.TotalMs += ms;
        if (ms > stat.MaxMs) stat.MaxMs = ms;
        stat.Bytes += json.Length;
        string hash = AreaRecords.Hash(AreaRecords.CanonicalOf(json));
        string before;
        if (pass > 0 && lastHash.TryGetValue(guid, out before) && before != hash)
        {
            passChanges++;
            if (Near(script)) stat.ChangesNear++;
            else stat.ChangesAlone++;
            string old;
            if (lastJson.TryGetValue(guid, out old)) CountFields(stat, old, json);
        }
        lastHash[guid] = hash;
        lastJson[guid] = json;
        classOf[guid] = name;
    }

    private static bool Near(SavableScript script)
    {
        Vector3 at = script.transform.position;
        Transform local = GameRefs.LocalPlayer;
        if (local != null && (local.position - at).sqrMagnitude <= NearMeters * NearMeters) return true;
        if (!Session.IsInLobby) return false;
        List<ulong> peers = Session.PeersInArea(area);
        for (int i = 0; peers != null && i < peers.Count; i++)
        {
            Transform shell = Puppet.ShellOf(peers[i]);
            if (shell != null && (shell.position - at).sqrMagnitude <= NearMeters * NearMeters) return true;
        }
        return false;
    }

    private static void CountFields(Stat stat, string oldJson, string newJson)
    {
        try
        {
            JObject a = JObject.Parse(oldJson);
            JObject b = JObject.Parse(newJson);
            foreach (JProperty p in b.Properties())
            {
                JToken was = a[p.Name];
                if (was != null && JToken.DeepEquals(was, p.Value)) continue;
                int n;
                stat.Fields.TryGetValue(p.Name, out n);
                stat.Fields[p.Name] = n + 1;
            }
        }
        catch (Exception)
        {
            // A record that is not an object (a lone $ref) has no fields to name.
        }
    }

    private static void Write()
    {
        try
        {
            string dir = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "BepInEx"), "coop-census");
            Directory.CreateDirectory(dir);
            double minutes = Math.Max((Time.unscaledTime - countingSince) / 60.0, 1.0 / 60.0);
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("class,objects,mean_ms,max_ms,mean_bytes,changes_per_min_alone,changes_per_min_near,changing_fields");
            List<string> names = new List<string>(stats.Keys);
            names.Sort(StringComparer.Ordinal);
            foreach (string name in names)
            {
                Stat s = stats[name];
                csv.Append(name).Append(',').Append(s.Objects).Append(',')
                    .Append((s.TotalMs / Math.Max(1, s.Captures)).ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.MaxMs.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.Bytes / Math.Max(1, s.Captures)).Append(',')
                    .Append((s.ChangesAlone / minutes).ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append((s.ChangesNear / minutes).ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(TopFields(s)).AppendLine();
            }
            string path = Path.Combine(dir, FileName(area) + ".csv");
            File.WriteAllText(path + ".tmp", csv.ToString());
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".tmp", path);
        }
        catch (Exception e)
        {
            CoopLog.Once("RecordCensus.Write", e);
        }
    }

    private static string TopFields(Stat s)
    {
        List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>(s.Fields);
        list.Sort((x, y) => y.Value.CompareTo(x.Value));
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < list.Count && i < MaxFieldsListed; i++)
        {
            if (text.Length > 0) text.Append(' ');
            text.Append(list[i].Key.Replace(",", "_").Replace(" ", "_")).Append(':').Append(list[i].Value);
        }
        return text.ToString();
    }

    private static string FileName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "unknown";
        StringBuilder text = new StringBuilder(name.Length);
        foreach (char c in name) text.Append(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : '_');
        return text.ToString();
    }

    // As a save starts the game has not written anything yet: capture a sample now, compare with the file later.
    private static void OnSavingStarted()
    {
        try
        {
            if (enabled == null || !enabled.Value || queue == null || queue.Length == 0 || saveReadAt >= 0f) return;
            if (Session.IsInLobby && !FreeRoam.IAmAuthority) return;
            Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int tries = 0; tries < SaveSample * 3 && hashes.Count < SaveSample; tries++)
            {
                SavableScript script = queue[random.Next(queue.Length)];
                if (script == null) continue;
                string guid;
                string json = RecordCapture.Capture(script, out guid, true);
                if (json == null || guid == null || hashes.ContainsKey(guid)) continue;
                hashes[guid] = AreaRecords.Hash(AreaRecords.CanonicalOf(json));
                classOf[guid] = script.GetType().Name;
            }
            saveHashes = hashes;
            saveArea = area;
            saveStartedUtc = DateTime.UtcNow.AddSeconds(-1);
        }
        catch (Exception e)
        {
            CoopLog.Once("RecordCensus.OnSavingStarted", e);
        }
    }

    private static void OnSavingDone()
    {
        if (saveHashes == null) return;
        saveFolder = SaveController.LastSaveFolderPath;
        saveReadAt = Time.unscaledTime + SaveReadDelay;
    }

    // Reading and hashing a 10+ MB area file takes about a second, so it runs off the main thread.
    private static void CompareSave()
    {
        saveReadAt = -1f;
        Dictionary<string, string> hashes = saveHashes;
        Dictionary<string, string> classes = new Dictionary<string, string>(classOf, StringComparer.Ordinal);
        string folder = saveFolder;
        string scene = saveArea;
        DateTime started = saveStartedUtc;
        saveHashes = null;
        if (hashes == null || string.IsNullOrEmpty(folder) || scene == null) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                saveResult = Compare(hashes, classes, folder, scene, started);
            }
            catch (Exception e)
            {
                saveResult = "census: the save comparison failed: " + e.GetBaseException().Message;
            }
        });
    }

    private static string Compare(Dictionary<string, string> hashes, Dictionary<string, string> classes, string folder, string scene, DateTime started)
    {
        Dictionary<string, string> manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] files = { Path.Combine(folder, scene + WorldShip.SceneSuffix), Path.Combine(folder, "Globals" + WorldShip.SceneSuffix) };
        foreach (string file in files)
        {
            if (!File.Exists(file) || File.GetLastWriteTimeUtc(file) < started) continue;
            Dictionary<string, string> part = AreaRecords.Manifest(File.ReadAllBytes(file));
            if (part == null) continue;
            foreach (KeyValuePair<string, string> pair in part) if (!manifest.ContainsKey(pair.Key)) manifest[pair.Key] = pair.Value;
        }
        if (manifest.Count == 0) return "census: no fresh save file of " + scene + " in " + folder + " to compare with";
        int match = 0;
        int missing = 0;
        Dictionary<string, int> off = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in hashes)
        {
            string saved;
            if (!manifest.TryGetValue(pair.Key, out saved))
            {
                missing++;
                continue;
            }
            if (saved == pair.Value)
            {
                match++;
                continue;
            }
            string name;
            if (!classes.TryGetValue(pair.Key, out name)) name = "?";
            int n;
            off.TryGetValue(name, out n);
            off[name] = n + 1;
        }
        StringBuilder text = new StringBuilder();
        text.Append("census: ").Append(match).Append('/').Append(hashes.Count - missing).Append(" live captures match the saved file of ").Append(scene);
        if (missing > 0) text.Append(", ").Append(missing).Append(" not in the file");
        if (off.Count > 0)
        {
            text.Append("; differ:");
            foreach (KeyValuePair<string, int> pair in off) text.Append(' ').Append(pair.Key).Append('=').Append(pair.Value);
        }
        return text.ToString();
    }
}
