using System;
using System.IO;
using System.Text;

internal static class RentJournalFile
{
    private const long MaxBytes = 2L * 1024 * 1024;

    public static bool Load(string path, out RentJournal journal)
    {
        journal = null;
        try
        {
            if (!File.Exists(path)) { journal = new RentJournal(); return true; }
            if (new FileInfo(path).Length > MaxBytes) return false;
            journal = RentJournal.Parse(File.ReadAllText(path, Encoding.UTF8));
            return journal != null;
        }
        catch (Exception) { return false; }
    }

    public static bool Save(string path, RentJournal journal)
    {
        if (string.IsNullOrEmpty(path) || journal == null) return false;
        string temp = path + ".tmp";
        try
        {
            string json = journal.Serialize();
            byte[] bytes = new UTF8Encoding(false).GetBytes(json);
            if (bytes.LongLength > MaxBytes) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
            return true;
        }
        catch (Exception)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
            return false;
        }
    }
}
