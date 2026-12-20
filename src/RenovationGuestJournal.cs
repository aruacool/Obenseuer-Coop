using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal enum RenovationGuestStage { Charged = 1, HostStored = 2, PaidSent = 3 }

internal sealed class RenovationGuestRecord
{
    public string Request;
    public string Quote;
    public byte[] ChargedProfile;
    public RenovationGuestStage Stage;
}

internal static class RenovationProfileProof
{
    private const long MaxProfile = 8 * 1024 * 1024;
    public static bool FileMatches(string path, string expectedHash)
    {
        try
        {
            FileInfo file = new FileInfo(path);
            if (!file.Exists || file.Length <= 0 || file.Length > MaxProfile || expectedHash == null || expectedHash.Length != 64) return false;
            return string.Equals(RenovationGuestJournal.Hash(File.ReadAllBytes(path)), expectedHash, StringComparison.Ordinal);
        }
        catch (Exception) { return false; }
    }
}

internal static class RenovationHostPath
{
    // Caller must separately verify the game's save folder is within its data directory.
    public static bool TryMake(string saveFolder, string worldId, out string path)
    {
        path = null;
        if (string.IsNullOrEmpty(saveFolder) || !Path.IsPathRooted(saveFolder) || string.IsNullOrEmpty(worldId) || worldId.Length > 64) return false;
        foreach (char c in worldId)
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
        try
        {
            string slot = Path.GetFullPath(saveFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string character = Path.GetDirectoryName(slot);
            if (string.IsNullOrEmpty(character)) return false;
            string root = Path.GetFullPath(character).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string result = Path.GetFullPath(Path.Combine(root, "Coop", "renovation-" + worldId + ".ledger"));
            if (!result.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
            path = result;
            return true;
        }
        catch (Exception) { return false; }
    }
}

// Persistent evidence only; callers must validate that path is in the active guest world.
// A journal is not proof that a game-save or network transaction committed.
internal static class RenovationGuestJournal
{
    private const int MaxProfile = 8 * 1024 * 1024;
    private const long MaxFile = 12 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    public static bool Save(string path, RenovationGuestRecord record)
    {
        if (string.IsNullOrEmpty(path) || !Valid(record)) return false;
        string tmp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            if (File.Exists(path))
            {
                RenovationGuestRecord old;
                if (!Load(path, out old) || old.Request != record.Request || old.Quote != record.Quote || record.Stage < old.Stage || Hash(old.ChargedProfile) != Hash(record.ChargedProfile)) return false;
            }
            string text = "RGJ1|" + (int)record.Stage + "|" + Encode(record.Request) + "|" + Encode(record.Quote) + "|" + Hash(record.ChargedProfile) + "|" + Convert.ToBase64String(record.ChargedProfile);
            byte[] bytes = Utf8.GetBytes(text);
            using (FileStream stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
            return true;
        }
        catch (Exception) { return false; }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { } }
    }

    public static bool Load(string path, out RenovationGuestRecord record)
    {
        record = null;
        try
        {
            FileInfo file = new FileInfo(path);
            if (!file.Exists || file.Length <= 0 || file.Length > MaxFile) return false;
            string[] fields = File.ReadAllText(path, Utf8).Split('|');
            int stage;
            if (fields.Length != 6 || fields[0] != "RGJ1" || !int.TryParse(fields[1], out stage) || stage < 1 || stage > 3) return false;
            RenovationGuestRecord found = new RenovationGuestRecord { Stage = (RenovationGuestStage)stage, Request = Decode(fields[2]), Quote = Decode(fields[3]), ChargedProfile = Convert.FromBase64String(fields[5]) };
            if (!Valid(found) || !string.Equals(Hash(found.ChargedProfile), fields[4], StringComparison.Ordinal)) return false;
            record = found;
            return true;
        }
        catch (Exception) { return false; }
    }

    public static string Hash(byte[] data)
    {
        using (SHA256 hash = SHA256.Create())
        {
            StringBuilder text = new StringBuilder(64);
            foreach (byte b in hash.ComputeHash(data)) text.Append(b.ToString("x2"));
            return text.ToString();
        }
    }

    private static bool Valid(RenovationGuestRecord record)
    {
        if (record == null || record.Stage < RenovationGuestStage.Charged || record.Stage > RenovationGuestStage.PaidSent || record.ChargedProfile == null || record.ChargedProfile.Length == 0 || record.ChargedProfile.Length > MaxProfile) return false;
        RenovationMessage request, quote;
        return RenovationWire.TryParse(record.Request, out request) && RenovationWire.TryParse(record.Quote, out quote) && RenovationCost.MatchesStage(request, quote);
    }

    private static string Encode(string text) { return Convert.ToBase64String(Utf8.GetBytes(text)); }
    private static string Decode(string text) { return Utf8.GetString(Convert.FromBase64String(text)); }
}
