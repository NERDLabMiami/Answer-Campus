#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using VNEngine;

namespace AnswerCampus.Simulation
{
    // Checks that the phone button only asks for attention about things the player hasn't seen,
    // run by PhoneNotificationTests in Assets/Tests/Simulation. Each throws on failure.
    public static class PhoneNotificationChecks
    {
        private static readonly string[] PrefKeys = { "messages", "lastReadMessages", "characterLocations" };
        // HomeCutsceneController.WriteCheckpoint, called when quitting to Home
        private static readonly string[] FloatKeys = { "CP_Week", "CP_DayOffset", "CP_DayPhase" };
        private static readonly string[] IntKeys = { "CP_HomeInitialized", "CP_SkippedClass", "CP_ClassAttendedThisWeek" };

        private static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("Check failed: " + what);
        }

        public static IEnumerator ReadMessages() => Isolated(() =>
        {
            SendFromBreanna("Lunch?");
            Check(PhoneIndicator.NeedsAttention(), "an unread text asks for attention");

            ReadAll();
            Check(!PhoneIndicator.NeedsAttention(), "a read text doesn't, even while a reply is owed");
            Check(TextThreads.GetAttentionCount(Character.BREANNA) == 1, "the friends list still shows the owed reply");
            Check(TextThreads.GetAttentionCount(Character.BREANNA, canReply: false) == 0,
                "a read text can't ask for a reply during a conversation");

            var asked = TextThreads.GetVisibleThread(Character.BREANNA)[0];
            TextThreads.SendPlayerResponse(Character.BREANNA, asked, asked.quickReplies[0], out _);
            Check(TextThreads.GetAttentionCount(Character.BREANNA) == 0, "answering clears the friends list");
        });

        public static IEnumerator QuitToHome() => Isolated(() =>
        {
            SendFromBreanna("Before leaving", canReply: false);
            PhoneIndicator.SetNewActivity(true);
            typeof(HomeCutsceneController).GetMethod("TakeDepartureSnapshot", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, null);

            PhoneIndicator.SetNewActivity(false); // what opening the phone does
            SendFromBreanna("During the conversation");
            ReadAll();
            HomeCutsceneController.RestoreDepartureSnapshot();
            Check(TextThreads.GetAll().Count == 1, "the abandoned conversation's text is un-sent");
            Check(!PhoneIndicator.NeedsAttention(), "what was seen before quitting to Home stays seen");

            SendFromBreanna("During the conversation");
            Check(PhoneIndicator.NeedsAttention(), "a replayed text is new again");
        });

        public static IEnumerator RepeatedNodes() => Isolated(() =>
        {
            var go = new GameObject("PhoneNotificationChecks");
            try
            {
                var contact = go.AddComponent<NodeContact>();
                contact.character = Character.SOFIA;
                RunTwice(contact, "contact");

                var agenda = go.AddComponent<NodeEvent>();
                agenda.information = new EventInfo { label = "Phone Check", week = 3 };
                RunTwice(agenda, "agenda event");
            }
            finally { UnityEngine.Object.Destroy(go); }
        });

        private static void RunTwice(Node node, string what)
        {
            int raised = 0;
            Action count = () => raised++;
            PhoneIndicator.SetNewActivity(false);
            node.go_to_next_node = false; // not part of a conversation

            node.Run_Node();
            Check(PhoneIndicator.NeedsAttention(), "a new " + what + " asks for attention");

            PhoneIndicator.ActivityChanged += count;
            try
            {
                PhoneIndicator.SetNewActivity(false);
                Check(raised == 1, "clearing the flag tells the phone button");
                node.Run_Node();
            }
            finally { PhoneIndicator.ActivityChanged -= count; }
            Check(!PhoneIndicator.NeedsAttention(), "repeating a known " + what + " doesn't");
        }

        private static void SendFromBreanna(string body, bool canReply = true) =>
            TextThreads.Deliver(new TextMessage(Character.BREANNA, body, "")
            {
                quickReplies = canReply ? new List<QuickReply> { new QuickReply { responseText = "Sure" } } : null
            });

        private static void ReadAll()
        {
            foreach (var m in TextThreads.GetVisibleThread(Character.BREANNA))
                TextThreads.MarkRead(Character.BREANNA, m);
        }

        // Runs with empty phone data and stats, then puts the developer's own back.
        private static IEnumerator Isolated(Action check)
        {
            var booleans = StatsManager.boolean_stats;
            var numbers = StatsManager.numbered_stats;
            var strings = StatsManager.string_stats;
            var items = StatsManager.items;
            var prefs = Array.ConvertAll(PrefKeys, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetString(k) : null);
            var floats = Array.ConvertAll(FloatKeys, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetFloat(k) : (float?)null);
            var ints = Array.ConvertAll(IntKeys, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            try
            {
                StatsManager.boolean_stats = new Dictionary<string, bool>();
                StatsManager.numbered_stats = new Dictionary<string, float>();
                StatsManager.string_stats = new Dictionary<string, string>();
                StatsManager.items = new List<string>();
                foreach (var key in PrefKeys) PlayerPrefs.DeleteKey(key);
                StatsManager.Set_Boolean_Stat("BREANNA_is_friend", true);
                check();
            }
            finally
            {
                StatsManager.boolean_stats = booleans;
                StatsManager.numbered_stats = numbers;
                StatsManager.string_stats = strings;
                StatsManager.items = items;
                for (int i = 0; i < PrefKeys.Length; i++)
                {
                    if (prefs[i] == null) PlayerPrefs.DeleteKey(PrefKeys[i]);
                    else PlayerPrefs.SetString(PrefKeys[i], prefs[i]);
                }
                for (int i = 0; i < FloatKeys.Length; i++)
                {
                    if (floats[i] == null) PlayerPrefs.DeleteKey(FloatKeys[i]);
                    else PlayerPrefs.SetFloat(FloatKeys[i], floats[i].Value);
                }
                for (int i = 0; i < IntKeys.Length; i++)
                {
                    if (ints[i] == null) PlayerPrefs.DeleteKey(IntKeys[i]);
                    else PlayerPrefs.SetInt(IntKeys[i], ints[i].Value);
                }
                PlayerPrefs.Save();
            }
            yield break;
        }
    }
}
#endif
