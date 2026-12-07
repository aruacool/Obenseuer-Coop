using System;
using System.Text;
using Newtonsoft.Json.Linq;

internal static class ProfileReceiptsTests
{
    public static void Run()
    {
        byte[] plain = Encoding.UTF8.GetBytes("{\"Date\":\"2026-12-07T10:00:00Z\",\"Data\":[{\"GUID\":\"Money\",\"amount\":12}]}");
        ProfileReceipts receipts = new ProfileReceipts();
        Check(receipts.Restore(plain), "old profiles accepted");
        Check(receipts.Add("abcd"), "receipt added");
        byte[] first = receipts.Embed(plain);
        JObject parsed = JObject.Parse(Encoding.UTF8.GetString(first));
        Check((int)parsed["Data"][0]["amount"] == 12 && (string)parsed["CoopTransactionReceipts"][0] == "abcd", "receipt and wallet in same document");
        Check(receipts.Add("ef01"), "second receipt added");
        receipts.Track("sha1", first);
        receipts.Track("sha2", receipts.Embed(plain));
        receipts.Ack("sha1");
        Check(receipts.Confirmed("abcd") && !receipts.Confirmed("ef01"), "ack covers only the snapshot");
        Check(receipts.ConfirmedHash("abcd") == "sha1" && receipts.ConfirmedHash("ef01") == null, "per receipt confirmation hash");
        receipts.Ack("sha2");
        Check(receipts.Confirmed("ef01"), "newer snapshot confirms later receipt");
        ProfileReceipts reopened = new ProfileReceipts();
        Check(reopened.Restore(first) && reopened.Contains("abcd") && !reopened.Contains("ef01"), "selected profile restored");
        Check(!reopened.Confirmed("abcd"), "local mirror unconfirmed");
        reopened.ConfirmRestored("selectedhash");
        Check(reopened.Confirmed("abcd") && reopened.ConfirmedHash("abcd") == "selectedhash", "host supplied profile confirmed");
        Check(!reopened.CanAdd("../unsafe"), "unsafe ID rejected");
        Check(reopened.Add("rollback") && reopened.RemoveUnconfirmed("rollback") && !reopened.Contains("rollback"), "unsent receipt can be removed");
        Check(!reopened.RemoveUnconfirmed("abcd"), "confirmed receipt cannot be removed");
        Check(reopened.Add("sentid"), "sent receipt added");
        reopened.Track("inflight", reopened.Embed(plain));
        Check(!reopened.RemoveUnconfirmed("sentid"), "in-flight receipt cannot be removed");
        for (int i = 0; i < 140; i++) reopened.Track("history" + i, plain);
        Check(!reopened.RemoveUnconfirmed("sentid"), "evicted tracking history cannot permit rollback of a sent receipt");
        Check(!reopened.Restore(Encoding.UTF8.GetBytes("{\"CoopTransactionReceipts\":[\"../unsafe\"]}")), "bad profile refused");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }
}
