using System;
using System.Reflection;
using HarmonyLib;

// Unity side of TradeSnapshot: reads and writes the trader's cash at a trade counter (Trade) and carries it next to
// the counter's Storage in container states, the same way StationState carries a crafting station.
internal static class TradeState
{
    private static readonly FieldInfo MoneyField = AccessTools.Field(typeof(Trade), "currentMoney");
    private static readonly FieldInfo StorageField = AccessTools.Field(typeof(Trade), "storage");
    private static readonly FieldInfo FurnitureField = AccessTools.Field(typeof(Trade), "furniture");

    public static bool Ready
    {
        get { return MoneyField != null && StorageField != null && FurnitureField != null; }
    }

    public static Trade TradeOf(Storage storage)
    {
        if (storage == null || !Ready) return null;
        Trade trade = storage.GetComponent<Trade>();
        if (trade == null) return null;
        Storage own = StorageField.GetValue(trade) as Storage;
        return own == null || own == storage ? trade : null;
    }

    // Trade.Start fills its storage field; before that the counter's Storage is the one on the same object.
    public static Storage StorageOf(Trade trade)
    {
        if (trade == null || !Ready) return null;
        Storage own = StorageField.GetValue(trade) as Storage;
        return own != null ? own : trade.GetComponent<Storage>();
    }

    public static TradeSnapshot Read(Trade trade)
    {
        TradeSnapshot s = new TradeSnapshot();
        s.Money = (float)MoneyField.GetValue(trade);
        s.Balance = trade.cumulativeTradeBalance;
        FurnitureShop furniture = FurnitureField.GetValue(trade) as FurnitureShop;
        if (furniture != null)
        {
            s.HasFurniture = true;
            s.FurnitureOc = Math.Max(0, furniture.currentOcMoney);
            s.FurnitureRm = Math.Max(0, furniture.currentRmMoney);
        }
        if (float.IsNaN(s.Money) || float.IsInfinity(s.Money) || s.Money < 0f) s.Money = 0f;
        return s;
    }

    public static void Write(Trade trade, TradeSnapshot s)
    {
        MoneyField.SetValue(trade, s.Money);
        trade.cumulativeTradeBalance = s.Balance;
        FurnitureShop furniture = FurnitureField.GetValue(trade) as FurnitureShop;
        if (furniture != null && s.HasFurniture)
        {
            furniture.currentOcMoney = s.FurnitureOc;
            furniture.currentRmMoney = s.FurnitureRm;
        }
    }

    public static string Wrap(Storage storage, string storageJson)
    {
        Trade trade = TradeOf(storage);
        if (trade == null || storageJson == null) return storageJson;
        try
        {
            return TradeSnapshot.Wrap(storageJson, Read(trade).Encode());
        }
        catch (Exception e)
        {
            CoopLog.Once("TradeState.Wrap", e);
            return null;
        }
    }

    public static string HashPart(Storage storage)
    {
        Trade trade = TradeOf(storage);
        if (trade == null) return "";
        try
        {
            return Read(trade).HashPart();
        }
        catch (Exception e)
        {
            CoopLog.Once("TradeState.HashPart", e);
            return "";
        }
    }

    // Checked before the storage part is written, so a broken snapshot refuses the whole state.
    public static bool Parse(Storage storage, string snapshotText, out TradeSnapshot snapshot)
    {
        snapshot = null;
        if (snapshotText == null) return true;
        if (TradeOf(storage) == null)
        {
            CoopLog.Log.Info("coop: a trade counter state arrived for a container with no trade counter here, its cash part is left out");
            return true;
        }
        snapshot = TradeSnapshot.Decode(snapshotText);
        return snapshot != null;
    }

    public static void Apply(Storage storage, TradeSnapshot snapshot)
    {
        if (snapshot == null) return;
        Trade trade = TradeOf(storage);
        if (trade == null) return;
        try
        {
            Write(trade, snapshot);
        }
        catch (Exception e)
        {
            CoopLog.Once("TradeState.Apply", e);
        }
    }
}
