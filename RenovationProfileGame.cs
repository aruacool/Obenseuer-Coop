using System;
using System.IO;

// Host checks the same newest profile that a reconnect would receive, using full SHA-256.
internal static class RenovationProfileGame
{
    public static bool Stored(ulong guest, string fullHash, string transactionId)
    {
        try
        {
            if (!Session.IsHost || !Session.Peers.Contains(guest) || string.IsNullOrEmpty(SaveController.LastSaveFolderPath)) return false;
            string path = ProfileStore.Find(SaveController.LastSaveFolderPath, guest);
            if (path == null || !RenovationProfileProof.FileMatches(path, fullHash)) return false;
            byte[] bytes = File.ReadAllBytes(path);
            if (!string.Equals(RenovationGuestJournal.Hash(bytes), fullHash, StringComparison.Ordinal)) return false;
            ProfileReceipts receipts = new ProfileReceipts();
            return receipts.Restore(bytes) && receipts.Contains(transactionId);
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationProfileGame.Stored", e);
            return false;
        }
    }
}
