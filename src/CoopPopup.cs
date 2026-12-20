using System;
using System.Collections.Generic;
using UnityEngine;

internal static class CoopPopup
{
    private sealed class Card
    {
        public string Key;
        public string Title;
        public string Text;
        public float NoticeUntil;
    }

    private const float NoticeWait = 20f;
    private const int MaxQueued = 3;
    private static readonly List<Card> queue = new List<Card>();

    public static void Show(string title, string text)
    {
        Show("", title, text);
    }

    public static void Show(string key, string title, string text)
    {
        try
        {
            if (string.IsNullOrEmpty(text)) return;
            if (queue.Count >= MaxQueued) queue.RemoveAt(0);
            Card card = new Card();
            card.Key = key;
            card.Title = string.IsNullOrEmpty(title) ? "Quest" : title;
            card.Text = text;
            queue.Add(card);
        }
        catch (Exception e)
        {
            CoopLog.Once("CoopPopup.Show", e);
        }
    }

    public static void EndLobby(bool deliberate)
    {
        queue.Clear();
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        while (queue.Count > 0)
        {
            Card card = queue[0];
            if (card.NoticeUntil != 0f && now >= card.NoticeUntil)
            {
                queue.RemoveAt(0);
                CoopLog.Once("CoopPopup.noticeDrop", "a quest popup was dropped: the game notice channel was not ready within " + NoticeWait + " s");
                continue;
            }
            if (!Notify(card)) return;
            queue.RemoveAt(0);
        }
    }

    private static bool Notify(Card card)
    {
        if (card == null) return true;
        string key = string.IsNullOrEmpty(card.Key) ? card.Title : card.Key;
        if (CoopNotice.Show("popup|" + key, card.Text, 5f)) return true;
        if (card.NoticeUntil == 0f) card.NoticeUntil = Time.unscaledTime + NoticeWait;
        return false;
    }

}
