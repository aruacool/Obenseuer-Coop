using System;
using System.Collections.Generic;
using System.IO;

internal static class RenovationGuestJournalTests
{
    public static void Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "renojournal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "journal");
        try
        {
            string hostPath;
            Check(RenovationHostPath.TryMake(Path.Combine(dir, "Autosave"), "AbC123", out hostPath) && hostPath.EndsWith("renovation-AbC123.ledger"), "world-scoped host path");
            Check(!RenovationHostPath.TryMake(Path.Combine(dir, "Autosave"), "../escape", out hostPath), "host path rejects traversal");
            string id = Guid.NewGuid().ToString("N");
            string request = RenovationWire.Request(id, 42, "2/walls", "path/contractor", false);
            string quote = RenovationWire.Quote(id, 42, 10, 0, new List<KeyValuePair<int, int>>());
            RenovationGuestRecord record = new RenovationGuestRecord { Request = request, Quote = quote, ChargedProfile = new byte[] { 10, 20, 30 }, Stage = RenovationGuestStage.Charged };
            Check(RenovationGuestJournal.Save(path, record), "save");
            string profilePath = Path.Combine(dir, "profile");
            File.WriteAllBytes(profilePath, record.ChargedProfile);
            Check(RenovationProfileProof.FileMatches(profilePath, RenovationGuestJournal.Hash(record.ChargedProfile)), "exact stored profile accepted");
            File.WriteAllBytes(profilePath, new byte[] { 10, 20, 31 });
            Check(!RenovationProfileProof.FileMatches(profilePath, RenovationGuestJournal.Hash(record.ChargedProfile)), "changed profile refused");
            File.Delete(profilePath);
            RenovationGuestRecord read;
            Check(RenovationGuestJournal.Load(path, out read) && read.Request == request && read.Quote == quote && read.ChargedProfile.Length == 3 && read.ChargedProfile[1] == 20, "round trip");
            record.Stage = RenovationGuestStage.HostStored;
            Check(RenovationGuestJournal.Save(path, record) && RenovationGuestJournal.Load(path, out read) && read.Stage == RenovationGuestStage.HostStored, "atomic replacement");
            record.Stage = RenovationGuestStage.Charged;
            Check(!RenovationGuestJournal.Save(path, record), "stage downgrade rejected");
            record.Stage = RenovationGuestStage.HostStored;
            record.Quote = RenovationWire.Quote(Guid.NewGuid().ToString("N"), 42, 10, 0, new List<KeyValuePair<int, int>>());
            Check(!RenovationGuestJournal.Save(path, record), "mismatched quote rejected");
            record.Quote = RenovationWire.Quote(id, 42, 0, 10, new List<KeyValuePair<int, int>>());
            Check(!RenovationGuestJournal.Save(Path.Combine(dir, "badjournal"), record), "wrong-stage currency rejected");
            Check(RenovationGuestJournal.Load(path, out read) && read.Quote == quote, "rejected save preserves existing record");
            File.AppendAllText(path, "x");
            Check(!RenovationGuestJournal.Load(path, out read), "corruption rejected");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (Directory.Exists(dir)) Directory.Delete(dir);
        }
    }

    private static void Check(bool condition, string why) { if (!condition) throw new Exception(why); }
}
