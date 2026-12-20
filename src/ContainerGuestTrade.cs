using System;
using ObenseuerCore;
using UnityEngine;

// A guest's side of a shared trade counter: the open waits for the authority's lock like any container, then the
// counter's own StartTrade runs again with the authority's stock and cash. What the guest has traded so far is sent
// as progress at most once a second, so the authority keeps it if the guest drops out before closing.
internal static partial class ContainerGuest
{
    private const float ProgressSeconds = 1f;
    private static Trade pendingTrade;
    private static bool tradeReentry;
    private static bool progressDirty;
    private static float progressAt;
    private static int progressBlob = -1;

    public static bool TradeReentry
    {
        get { return tradeReentry; }
    }

    // False when the counter has no shared key: the guest then trades on their own copy, as before shared counters.
    public static bool OnEnterTrade(Trade trade, Storage storage)
    {
        if (ContainerWire.KeyOf(storage) == null)
        {
            CoopLog.Once("ContainerGuest.tradeKey", "coop: a trade counter has no shared key, the guest trades on their own copy of it");
            return false;
        }
        OnEnter(storage, false);
        pendingTrade = pendingStorage == storage ? trade : null;
        return true;
    }

    public static void TradeChanged(Storage storage)
    {
        if (storage != null && storage == open && openKey != null) progressDirty = true;
    }

    private static Trade TakePendingTrade(Storage storage)
    {
        Trade trade = pendingTrade;
        pendingTrade = null;
        return trade != null && storage != null && TradeState.StorageOf(trade) == storage ? trade : null;
    }

    private static void ResetProgress()
    {
        progressDirty = false;
        progressAt = 0f;
        progressBlob = -1;
    }

    private static void TradeTick()
    {
        if (!progressDirty) return;
        if (open == null || openKey == null || openLockId == null)
        {
            progressDirty = false;
            return;
        }
        if (Time.unscaledTime - progressAt < ProgressSeconds || SaveData.Busy) return;
        progressAt = Time.unscaledTime;
        progressDirty = false;
        string json = ContainerWire.Capture(open, openKey);
        if (json == null) return;
        if (progressBlob >= 0 && NetBlob.Progress(progressBlob) >= 0f) NetBlob.Cancel(progressBlob);
        progressBlob = NetBlob.Send(FreeRoam.Authority, ContainerWire.ModId, TradeSnapshot.ProgressName(ContainerWire.BlobNameOf(openKey, openLockId)), ContainerWire.Bytes(json));
        if (progressBlob < 0) CoopLog.Once("ContainerGuest.progress", "coop: the trade counter progress could not be sent, the close still sends the final state");
    }

    private static void EndPanel(Storage running)
    {
        Trade trade = TradeState.TradeOf(running);
        if (trade != null) trade.EndTrade();
        else running.ExitExternally();
    }
}
