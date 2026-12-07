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

    // For a guest who is gone: whether the newest profile the host stored for it (the one the guest
    // gets back when it rejoins) already paid this transaction, and that profile's hash.
    public static bool StoredReceipt(ulong guest, string transactionId, out string fullHash)
    {
        fullHash = null;
        try
        {
            if (!Session.IsHost || string.IsNullOrEmpty(SaveController.LastSaveFolderPath)) return false;
            string path = ProfileStore.Find(SaveController.LastSaveFolderPath, guest);
            if (path == null) return false;
            byte[] bytes = File.ReadAllBytes(path);
            ProfileReceipts receipts = new ProfileReceipts();
            if (!receipts.Restore(bytes) || !receipts.Contains(transactionId)) return false;
            fullHash = RenovationGuestJournal.Hash(bytes);
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationProfileGame.StoredReceipt", e);
            return false;
        }
    }
}
