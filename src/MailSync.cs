using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// One pile of mail by the tenement door for everyone. The game gives every player their own mail, so in co-op each of us
// had their own junk letters there. The host's mail is the pile now: its daily letters are the only ones, everybody sees
// the same amount, and whoever takes it takes it for all. Letters a guest's own game still receives go into the pile too.
// Bills and parcel cards stay with the player they belong to: only that player's game can settle them.
internal static class MailSync
{
    private const float CheckEvery = 0.5f;
    private const float ResendEvery = 5f;
    private const int MaxWaiting = 64;
    private static readonly FieldInfo Received = AccessTools.Field(typeof(MailController), "receivedMail");
    private static readonly FieldInfo Card = AccessTools.Field(typeof(MailController), "parcelCard");
    private static readonly FieldInfo Amounts = AccessTools.Field(typeof(Mailbox), "onMailAmount");
    private static readonly FieldInfo Taken = AccessTools.Field(typeof(Mailbox), "onMailTaken");
    private static readonly FieldInfo Arrived = AccessTools.Field(typeof(Mailbox), "onMailReceived");
    private static readonly FieldInfo BoxMode = AccessTools.Field(typeof(Mailbox), "mode");
    private static readonly List<KeyValuePair<ulong, MailMsg>> waiting = new List<KeyValuePair<ulong, MailMsg>>();
    private static bool installed;
    private static float nextCheck, nextSend;
    private static int sentCount = -1;
    // On a guest: what lies in the host's pile, -1 until the host said.
    private static int pile = -1;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".mail");
        try
        {
            if (Received == null || Card == null || Amounts == null || Taken == null || Arrived == null || BoxMode == null) throw new MissingFieldException("a mail field is gone");
            Patch(harmony, typeof(MailController), "GetMailAmount", null, "AmountPostfix");
            Patch(harmony, typeof(Mailbox), "TakeMail", "TakePrefix", null);
            Patch(harmony, typeof(RandommailSender), "CurrentTime", "RandomPrefix", null);
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("MailSync.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    private static void Patch(Harmony harmony, Type type, string name, string prefix, string postfix)
    {
        MethodInfo m = AccessTools.Method(type, name);
        if (m == null) throw new MissingMethodException(type.Name, name);
        harmony.Patch(m, prefix == null ? null : new HarmonyMethod(typeof(MailSync), prefix), postfix == null ? null : new HarmonyMethod(typeof(MailSync), postfix));
    }

    public static void Reset()
    {
        pile = -1;
        sentCount = -1;
        waiting.Clear();
    }

    private static bool Guest
    {
        get { return installed && GuestSession.InHostWorld; }
    }

    private static bool Busy
    {
        get { return SaveData.Busy || SaveController.Loading || MailController.instance == null; }
    }

    public static void AmountPostfix(ref int __result)
    {
        if (Guest && pile > 0) __result += pile;
    }

    // The daily junk mail: the host's is everyone's.
    public static bool RandomPrefix()
    {
        return !Guest;
    }

    // The game's own routine then takes what is only yours and clears the pile from the floor.
    public static void TakePrefix()
    {
        try
        {
            if (!Guest || pile <= 0) return;
            if (!Session.Send(Session.HostId, MailWire.Channel, MailWire.Take(), true))
            {
                CoopNotice.Show("mail", "The host could not be reached, the shared mail stays", 3f);
                return;
            }
            CoopLog.Log.Info("coop: mail: took the shared pile of " + pile);
            pile = 0;
        }
        catch (Exception e)
        {
            CoopLog.Once("MailSync.Take", e);
        }
    }

    public static void Tick()
    {
        try
        {
            float now = Time.unscaledTime;
            if (!installed || now < nextCheck) return;
            nextCheck = now + CheckEvery;
            if (!Session.IsInLobby)
            {
                if (pile >= 0 || sentCount >= 0 || waiting.Count > 0) Reset();
                return;
            }
            if (Busy) return;
            for (int i = 0; i < waiting.Count; i++) Run(waiting[i].Key, waiting[i].Value);
            waiting.Clear();
            if (Session.IsHost) Publish(now);
            else if (Guest && pile >= 0 && GuestSession.Current == GuestSession.Phase.Loaded) PostOwn();
        }
        catch (Exception e)
        {
            waiting.Clear();
            CoopLog.Once("MailSync.Tick", e);
        }
    }

    private static List<MailController.Mail> Own()
    {
        return (List<MailController.Mail>)Received.GetValue(MailController.instance);
    }

    private static bool Personal(MailController.Mail mail)
    {
        MailController.ItemMail item = mail as MailController.ItemMail;
        if (item == null) return false;
        if (item.item == null) return true;
        ItemReference card = Card.GetValue(MailController.instance) as ItemReference;
        if (card != null && card.ID == item.item.ID) return true;
        if (item.meta == null) return false;
        for (int i = 0; i < item.meta.Length; i++) if (item.meta[i] is OS.Items.ItemInvoiceData) return true;
        return false;
    }

    private static void Publish(float now)
    {
        int n = 0;
        foreach (MailController.Mail mail in Own()) if (mail != null && !Personal(mail)) n++;
        if (n == sentCount && now < nextSend) return;
        sentCount = n;
        nextSend = now + ResendEvery;
        Session.SendAll(MailWire.Channel, MailWire.Count(n), true);
    }

    private static void PostOwn()
    {
        List<MailController.Mail> own = Own();
        for (int i = own.Count - 1; i >= 0; i--)
        {
            MailController.ItemMail letter = own[i] as MailController.ItemMail;
            string meta, refused;
            if (letter == null || letter.amount <= 0 || Personal(letter) || ItemMeta.LosesData(letter.meta) || !ItemMeta.TryEncode(letter.meta, out meta, out refused)) continue;
            if (!Session.Send(Session.HostId, MailWire.Channel, MailWire.Post(letter.item.ID, letter.amount, letter.mailName, meta), true)) return;
            own.RemoveAt(i);
            CoopLog.Log.Info("coop: mail: my letter " + letter.mailName + " went into the shared pile");
            GuestProfile.AfterTransfer();
        }
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            MailMsg m;
            if (!installed || !Session.IsInLobby || !Session.Peers.Contains(from)) return;
            if (!MailWire.TryParse(text, out m))
            {
                CoopLog.Once("MailSync.bad", "coop: dropped an invalid mail message from " + from);
                return;
            }
            bool asks = m.Kind == 'T' || m.Kind == 'P';
            if (asks ? !Session.IsHost : from != Session.HostId) return;
            if (!Busy) Run(from, m);
            else if (waiting.Count < MaxWaiting) waiting.Add(new KeyValuePair<ulong, MailMsg>(from, m));
        }
        catch (Exception e)
        {
            CoopLog.Once("MailSync.Handle", e);
        }
    }

    private static void Run(ulong from, MailMsg m)
    {
        if (m.Kind == 'T') GiveAll(from);
        else if (m.Kind == 'P') AddToPile(from, m);
        else if (!Guest) return;
        else if (m.Kind == 'C')
        {
            if (m.Count == pile) return;
            bool more = m.Count > Math.Max(pile, 0);
            pile = m.Count;
            Show(more);
        }
        else Receive(m);
    }

    // ---- the host's side

    private static void GiveAll(ulong to)
    {
        MailController mc = MailController.instance;
        int given = 0;
        foreach (MailController.Mail mail in mc.FetchMail(true))
        {
            if (mail == null || Personal(mail)) continue;
            mc.RemoveMailFromReceivedList(mail);
            given++;
            try
            {
                Give(to, mail);
            }
            catch (Exception e)
            {
                CoopLog.Log.Error("coop: mail: the letter " + mail.mailName + " could not be handed over: " + e.Message);
            }
        }
        CoopLog.Log.Info("coop: mail: " + Session.DisplayName(to) + " took " + given + " letter(s) from the shared pile");
        Show(false);
        nextCheck = 0f;
        sentCount = -1;
    }

    private static void Give(ulong to, MailController.Mail mail)
    {
        MailController.ItemMail item = mail as MailController.ItemMail;
        MailController.MoneyMail money = mail as MailController.MoneyMail;
        BundleMail bundle = mail as BundleMail;
        if (item != null)
        {
            GiveItem(to, item.item, item.amount, item.meta, mail.mailName);
            return;
        }
        if (money != null)
        {
            Session.Send(to, MailWire.Channel, MailWire.Money(money.money.RM, money.money.OC, mail.mailName), true);
            return;
        }
        if (bundle != null)
        {
            // What can be carried goes to the taker, the rest of the bundle (tasks, notes, furniture) to the shared world.
            for (int i = 0; bundle.items != null && i < bundle.items.Count; i++) GiveItem(to, bundle.items[i].item, bundle.items[i].amount, bundle.items[i].meta, mail.mailName);
            if (bundle.items != null) bundle.items.Clear();
            if (bundle.money.RM > 0f || bundle.money.OC > 0) Session.Send(to, MailWire.Channel, MailWire.Money(bundle.money.RM, bundle.money.OC, mail.mailName), true);
            bundle.money = new Money.money(0, 0f);
        }
        // Notes and recipes reach everyone through the shared journal, furniture the shared stash, tasks the host's quests.
        MailController.instance.TakeMailitem(mail, false);
        Session.Send(to, MailWire.Channel, MailWire.Done(mail.mailName), true);
    }

    private static void GiveItem(ulong to, ItemReference item, int amount, object[] meta, string name)
    {
        if (item == null || amount <= 0) return;
        string text, refused;
        if (!ItemMeta.TryEncode(meta, out text, out refused))
        {
            CoopLog.Log.Info("coop: mail: the details of item " + item.ID + " in " + name + " cannot travel (" + refused + "), a plain one is sent");
            text = "";
        }
        Session.Send(to, MailWire.Channel, MailWire.Letter(item.ID, amount, name, text), true);
    }

    private static void AddToPile(ulong from, MailMsg m)
    {
        List<MailController.Mail> own = Own();
        foreach (MailController.Mail have in own)
        {
            // Something that happens in every player's game sends the same letter in each: one is enough.
            MailController.ItemMail same = have as MailController.ItemMail;
            if (same != null && same.item != null && same.item.ID == m.ItemId && same.amount == m.Amount && MailWire.Clean(same.mailName) == m.Name) return;
        }
        MailController.ItemMail letter = LetterOf(m);
        if (letter == null) return;
        own.Add(letter);
        CoopLog.Log.Info("coop: mail: the letter " + m.Name + " of " + Session.DisplayName(from) + " lies in the shared pile");
        Show(true);
    }

    private static MailController.ItemMail LetterOf(MailMsg m)
    {
        ItemReference item = new ItemReference(m.ItemId);
        object[] meta;
        string refused;
        if (item.Item == null || !ItemMeta.TryDecode(m.Meta, out meta, out refused))
        {
            CoopLog.Log.Info("coop: mail: the letter " + m.Name + " (item " + m.ItemId + ") is not known here and was dropped");
            return null;
        }
        return new MailController.ItemMail { mailName = m.Name, item = item, amount = m.Amount, meta = ItemMeta.Merge(item.Item, m.Amount, meta) };
    }

    // ---- the taker's side

    private static void Receive(MailMsg m)
    {
        if (m.Kind == 'X')
        {
            CoopNotice.Show("mail." + m.Name, "Mail: " + m.Name, 1f);
            return;
        }
        MailController.Mail mail = m.Kind == 'M' ? new MailController.MoneyMail { mailName = m.Name, money = new Money.money(m.OC, m.RM) } : (MailController.Mail)LetterOf(m);
        if (mail == null) return;
        MailController.instance.TakeMailitem(mail, false);
        GuestProfile.AfterTransfer();
        CoopLog.Log.Info("coop: mail: got " + m.Name);
    }

    // The letters on the floor, as the game shows them when mail comes in or is taken.
    private static void Show(bool more)
    {
        int n = MailController.instance.GetMailAmount();
        foreach (Mailbox box in UnityEngine.Object.FindObjectsByType<Mailbox>(FindObjectsSortMode.None))
        {
            if ((int)BoxMode.GetValue(box) != 0) continue;
            Outputs.output[] amounts = Amounts.GetValue(box) as Outputs.output[];
            for (int i = 0; amounts != null && i < amounts.Length; i++) amounts[i].Fire(n);
            Relay relay = n == 0 ? Taken.GetValue(box) as Relay : more ? Arrived.GetValue(box) as Relay : null;
            if (relay != null) relay.triggerOutputs();
        }
    }
}
