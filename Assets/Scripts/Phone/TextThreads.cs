using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VNEngine;

[Serializable]
public struct CharacterReadMarker
{
    public Character character;
    public long lastReadUnixTime;
}

/// <summary>
/// The stored text messages, and the single source of truth for what a thread shows and what the
/// player still has to deal with. The thread panel, the friends list and every phone button read
/// from here, so a badge can't disagree with the thread it points at.
/// </summary>
public static class TextThreads
{
    const string Key = "messages";
    const string ReadKey = "lastReadMessages";

    // Seconds kept free after every delivered message. The player's reply (+1) and the NPC's answer
    // to it (+2) are stamped into this gap, so they always sort directly after the message they
    // answer, even when two messages are delivered within the same second.
    const long ReplyGap = 3;

    /// <summary>Raised whenever messages or read markers change.</summary>
    public static event Action Changed;

    static int Stat(string name) => Mathf.RoundToInt(StatsManager.Get_Numbered_Stat(name));
    static int CurrentWeek => Stat("Week");

    // ---- Storage ----
    public static List<TextMessage> GetAll()
        => PlayerPrefsExtra.GetList<TextMessage>(Key, new List<TextMessage>());

    public static void SaveAll(List<TextMessage> all)
    {
        PlayerPrefsExtra.SetList(Key, all);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    /// <summary>Everything sent to or from this character, oldest first. Empty until they're a contact.</summary>
    public static List<TextMessage> GetThread(Character other)
    {
        // A message can be sent by a NodeMessage running in a different character's conversation,
        // so the sender isn't guaranteed to be someone the player has met. Stored messages become
        // visible once they're added via NodeContact; no re-delivery needed.
        if (!Friend.IsFriend(other)) return new List<TextMessage>();
        return GetAll().Where(m => m.from == other).OrderBy(m => m.unixTime).ToList();
    }

    // ---- What the player sees ----

    /// <summary>
    /// True while the player can still answer this message. Overtaken messages stay in the thread
    /// as history: either CloseOvertakenBy removed their replies, or closesAfterWeeks has run out.
    /// </summary>
    public static bool IsAwaitingReply(TextMessage m)
    {
        if (m.isPlayer || m.quickReplies == null || m.quickReplies.Count == 0 || !IsUnlocked(m)) return false;
        if (m.closesAfterWeeks <= 0 || m.weekStamp <= 0) return true;
        int openedWeek = Mathf.Max(m.weekStamp - 1, m.unlockWeek);
        return CurrentWeek - openedWeek < m.closesAfterWeeks;
    }

    static bool IsUnlocked(TextMessage m) => m.unlockWeek <= 0 || CurrentWeek >= m.unlockWeek;

    /// <summary>
    /// The thread up to and including the oldest message still awaiting a reply. Anything newer is
    /// queued behind it, so replies are always given in the order the conversation happened.
    /// </summary>
    public static List<TextMessage> GetVisibleThread(Character who)
    {
        var all = GetThread(who);
        int pending = all.FindIndex(IsAwaitingReply);
        return pending < 0 ? all : all.GetRange(0, pending + 1);
    }

    // ---- What needs attention ----

    /// <summary>
    /// Visible messages the player hasn't read. Queued messages aren't counted until they're revealed.
    /// </summary>
    public static int GetUnreadCount(Character who)
    {
        long lastRead = GetLastRead(who);
        return GetVisibleThread(who).Count(m => !m.isPlayer && m.unixTime > lastRead && IsUnlocked(m));
    }

    /// <summary>
    /// The friends list badge: unread messages, plus one if the player has read a message but still
    /// owes it a reply. The owed reply only counts when the phone lets the player answer (canReply),
    /// so reading a thread during a conversation clears its badge until the player is back home.
    /// </summary>
    public static int GetAttentionCount(Character who, bool canReply = true)
    {
        int count = GetUnreadCount(who);
        if (!canReply) return count;
        var last = GetVisibleThread(who).LastOrDefault();
        if (last != null && last.unixTime <= GetLastRead(who) && IsAwaitingReply(last)) count++;
        return count;
    }

    /// <summary>
    /// Whether any contact has an unread message. This drives the phone buttons; owed replies are
    /// left out so a message the player has already seen doesn't animate the button again.
    /// </summary>
    public static bool AnyUnread() => GetAll().Select(m => m.from).Distinct().Any(who => GetUnreadCount(who) > 0);

    static List<CharacterReadMarker> GetMarkers()
        => PlayerPrefsExtra.GetList<CharacterReadMarker>(ReadKey, new List<CharacterReadMarker>());

    static long GetLastRead(Character who)
    {
        var markers = GetMarkers();
        int i = markers.FindIndex(m => m.character == who);
        return i >= 0 ? markers[i].lastReadUnixTime : 0;
    }

    /// <summary>Marks the thread read up to the last message actually shown. Never moves backwards.</summary>
    public static void MarkRead(Character who, TextMessage lastShown)
    {
        if (who == Character.NONE || lastShown == null) return;

        var markers = GetMarkers();
        int i = markers.FindIndex(m => m.character == who);
        if (i >= 0 && markers[i].lastReadUnixTime >= lastShown.unixTime) return;

        var marker = new CharacterReadMarker { character = who, lastReadUnixTime = lastShown.unixTime };
        if (i >= 0) markers[i] = marker;
        else markers.Add(marker);
        PlayerPrefsExtra.SetList(ReadKey, markers);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    // ---- Sending ----

    /// <summary>Stores a copy of an authored NPC message, stamped with the time and in-game date it was sent.</summary>
    public static void Deliver(TextMessage authored)
    {
        var all = GetAll();
        // Deep copy: the authored message is a live scene object and must never be edited by replies.
        var msg = JsonUtility.FromJson<TextMessage>(JsonUtility.ToJson(authored));
        msg.isPlayer = false;
        // Dated by the visit it was sent during (HomeCutsceneController.RecordVisitDate). The
        // fallback covers a scene played directly in the editor.
        bool visiting = StatsManager.Numbered_Stat_Exists("VisitWeek");
        msg.weekStamp = Stat(visiting ? "VisitWeek" : "Week") + 1;
        msg.dayOffset = Stat(visiting ? "VisitDayOffset" : "DayOffset");
        // Always newer than the read marker, which outlives messages un-sent by quitting to Home.
        msg.unixTime = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), GetLastRead(msg.from) + 1);
        foreach (var m in all)
            if (m.from == msg.from) msg.unixTime = Math.Max(msg.unixTime, m.unixTime + ReplyGap);

        all.Add(msg);
        SaveAll(all);
    }

    /// <summary>
    /// Records the player's reply and the NPC's scripted answer together, before either is animated,
    /// so leaving the phone partway through can't lose the answer. npcReply is null if there is none.
    /// </summary>
    public static TextMessage SendPlayerResponse(Character to, TextMessage repliedTo, QuickReply reply, out TextMessage npcReply)
    {
        var all = GetAll();

        // repliedTo came from an earlier read, so match the stored message by value.
        var stored = all.FirstOrDefault(m =>
            !m.isPlayer && m.from == to && m.unixTime == repliedTo.unixTime && m.body == repliedTo.body);
        if (stored != null) stored.quickReplies = null;

        // Both keep the original message's date, so a late reply stays part of that day's exchange.
        var playerMsg = new TextMessage(to, reply.ComposePlayerMessage(), location: null)
            { isPlayer = true, unixTime = repliedTo.unixTime + 1, weekStamp = repliedTo.weekStamp, dayOffset = repliedTo.dayOffset };
        all.Add(playerMsg);

        npcReply = null;
        if (!string.IsNullOrWhiteSpace(reply.npcResponse))
        {
            npcReply = new TextMessage(to, reply.npcResponse, location: null)
                { unixTime = repliedTo.unixTime + 2, weekStamp = repliedTo.weekStamp, dayOffset = repliedTo.dayOffset };
            all.Add(npcReply);
        }

        SaveAll(all);
        return playerMsg;
    }

    // ---- Overtaken messages ----

    /// <summary>
    /// The player has started this character's conversation at this location. Any unanswered message
    /// it overtakes loses its replies and stays in the thread as history.
    /// </summary>
    public static void CloseOvertakenBy(Character character, string location)
    {
        var all = GetAll();
        bool changed = false;
        foreach (var m in all)
        {
            if (m.isPlayer || m.quickReplies == null || m.quickReplies.Count == 0) continue;

            var closer = m.closedByCharacter != Character.NONE ? m.closedByCharacter : m.from;
            string place = string.IsNullOrEmpty(m.closedByLocation) ? m.location : m.closedByLocation;
            if (closer != character || string.IsNullOrEmpty(place) || place != location) continue;

            m.quickReplies = null;
            changed = true;
        }
        if (changed) SaveAll(all);
    }
}
