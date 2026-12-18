#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using VNEngine;

namespace AnswerCampus.Simulation
{
    // Checks for FootballInvites: which post-game conversation plays, and which invites count for a
    // game. Run by FootballInviteTests in Assets/Tests/Simulation. Each throws on failure.
    public static class FootballInviteChecks
    {
        private static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("Check failed: " + what);
        }

        private static FootballInvites.PostGameCandidate C(bool active = false, int order = 0, bool bleachers = false, bool seen = false) =>
            new FootballInvites.PostGameCandidate { activeInvite = active, inviteOrder = order, inBleachers = bleachers, seen = seen };

        public static void LatestActiveInviteWins()
        {
            // Leilani (listed first) was invited to a game the player skipped and still sits in the stands;
            // Breanna invited the player to this one.
            var list = new List<FootballInvites.PostGameCandidate> { C(order: 1, bleachers: true), C(active: true, order: 2, bleachers: true) };
            Check(FootballInvites.PickPostGame(list) == 1, "Breanna's conversation plays, not the stale Leilani one");
        }

        public static void TwoActiveInvites()
        {
            var list = new List<FootballInvites.PostGameCandidate> { C(active: true, order: 3), C(active: true, order: 5), C(active: true, order: 4) };
            Check(FootballInvites.PickPostGame(list) == 1, "the most recent of two active invites wins");
        }

        public static void ActiveSeen_FallsBackToBleachers()
        {
            var list = new List<FootballInvites.PostGameCandidate>
            {
                C(order: 1),                                         // stale, never in the bleachers
                C(active: true, order: 4, bleachers: true, seen: true),
                C(order: 2, bleachers: true),
                C(order: 3, bleachers: true)
            };
            Check(FootballInvites.PickPostGame(list) == 2, "first unseen bleachers character in list order");
        }

        public static void StaleNotInBleachers_RepeatableFallback()
        {
            var list = new List<FootballInvites.PostGameCandidate> { C(order: 1), C(order: 2, bleachers: true, seen: true) };
            Check(FootballInvites.PickPostGame(list) == -1, "no candidate means the repeatable conversation");
        }

        public static void InviteMatchesItsGame()
        {
            var weeks = new[] { 3, 5, 7, 9, 11, 13 };
            Check(FootballInvites.IsInviteForGame(3, 3, weeks), "week 3 invite is for the week 3 game");
            Check(!FootballInvites.IsInviteForGame(3, 5, weeks), "week 3 invite isn't for the week 5 game");
            Check(FootballInvites.IsInviteForGame(4, 5, weeks), "week 4 invite is for the week 5 game");
            Check(!FootballInvites.IsInviteForGame(6, 5, weeks), "week 6 invite isn't for the week 5 game");
            Check(!FootballInvites.IsInviteForGame(0, 5, weeks), "an invite with no week (old save) is never active");
        }

        // Records real invites against a known schedule, then routes the post-game conversation.
        public static void RecordedInvitesRoute()
        {
            var booleans = StatsManager.boolean_stats;
            var numbers = StatsManager.numbered_stats;
            var strings = StatsManager.string_stats;
            try
            {
                StatsManager.boolean_stats = new Dictionary<string, bool>();
                StatsManager.numbered_stats = new Dictionary<string, float>();
                StatsManager.string_stats = new Dictionary<string, string>();
                var games = new List<FootballGame>();
                foreach (int w in new[] { 3, 5, 7 }) games.Add(new FootballGame { week = w, isHome = true });
                StatsManager.Set_String_Stat("FootballSchedule", JsonUtility.ToJson(new FootballGameListWrapper { games = games }));

                StatsManager.Set_Numbered_Stat("Week", 3);
                FootballInvites.RecordInvite(Character.LEILANI); // player skips this game
                StatsManager.Set_Numbered_Stat("Week", 5);
                FootballInvites.RecordInvite(Character.BREANNA);
                FootballInvites.MarkInBleachers(Character.LEILANI);
                FootballInvites.MarkInBleachers(Character.BREANNA);

                var order = new[] { Character.LEILANI, Character.BREANNA };
                int Pick(int week)
                {
                    var list = new List<FootballInvites.PostGameCandidate>();
                    foreach (var c in order) list.Add(FootballInvites.CandidateFor(c, week));
                    int i = FootballInvites.PickPostGame(list);
                    if (i >= 0) FootballInvites.MarkPostGameSeen(order[i]);
                    return i;
                }

                Check(FootballInvites.IsActiveFor(Character.BREANNA, 5) && !FootballInvites.IsActiveFor(Character.LEILANI, 5), "only Breanna's invite is for week 5");
                Check(Pick(5) == 1, "week 5 game: Breanna's conversation");
                Check(Pick(7) == 0, "week 7 game, no new invite: Leilani from the bleachers");
                Check(Pick(9) == -1, "nobody left: repeatable conversation");
            }
            finally
            {
                StatsManager.boolean_stats = booleans;
                StatsManager.numbered_stats = numbers;
                StatsManager.string_stats = strings;
            }
        }

        // Runs body with empty stats, restoring the real ones afterwards.
        private static void WithCleanStats(Action body)
        {
            var booleans = StatsManager.boolean_stats;
            var numbers = StatsManager.numbered_stats;
            var strings = StatsManager.string_stats;
            try
            {
                StatsManager.boolean_stats = new Dictionary<string, bool>();
                StatsManager.numbered_stats = new Dictionary<string, float>();
                StatsManager.string_stats = new Dictionary<string, string>();
                body();
            }
            finally
            {
                StatsManager.boolean_stats = booleans;
                StatsManager.numbered_stats = numbers;
                StatsManager.string_stats = strings;
            }
        }

        // Who sat in the bleachers is remembered for the last game only.
        public static void AtLastGameFollowsTheLastGame() => WithCleanStats(() =>
        {
            Check(!FootballInvites.WasAtLastGame(Character.LEILANI), "no game played yet");

            FootballInvites.MarkAtGame(Character.LEILANI, 3);
            FootballInvites.MarkAtGame(Character.DEEPAK, 3);
            FootballInvites.RecordLastGame(3, false);
            Check(FootballInvites.WasAtLastGame(Character.LEILANI) && FootballInvites.WasAtLastGame(Character.DEEPAK), "both at the week 3 game");
            Check(!FootballInvites.WasAtLastGame(Character.BREANNA), "Breanna wasn't there");
            Check(!FootballInvites.LastGameWasRival(), "week 3 wasn't the rival");

            FootballInvites.MarkAtGame(Character.LEILANI, 5);
            FootballInvites.RecordLastGame(5, true);
            Check(FootballInvites.WasAtLastGame(Character.LEILANI), "Leilani at the week 5 game");
            Check(!FootballInvites.WasAtLastGame(Character.DEEPAK), "Deepak only went in week 3");
            Check(FootballInvites.LastGameWasRival(), "week 5 was the rival");
        });

        public static void LastGameWasLastWeek() => WithCleanStats(() =>
        {
            StatsManager.Set_Numbered_Stat("Week", 4);
            Check(!FootballInvites.LastGameWasLastWeek(), "no game played yet");
            FootballInvites.RecordLastGame(3, false);
            StatsManager.Set_Numbered_Stat("Week", 3);
            Check(!FootballInvites.LastGameWasLastWeek(), "same week as the game");
            StatsManager.Set_Numbered_Stat("Week", 4);
            Check(FootballInvites.LastGameWasLastWeek(), "the week after the game");
            StatsManager.Set_Numbered_Stat("Week", 5);
            Check(!FootballInvites.LastGameWasLastWeek(), "two weeks after the game");
        });

        public static void RivalAlwaysScheduledLast() => WithCleanStats(() =>
        {
            for (int run = 0; run < 200; run++)
            {
                FootballScheduler.GenerateSchedule();
                var games = FootballScheduler.GetAllGames();
                int last = 0;
                foreach (var g in games) if (g.week > last) last = g.week;
                var rivals = games.FindAll(g => g.opponent.isRival);
                Check(rivals.Count == 1 && rivals[0].week == last, "the rival is the last game, every schedule");
            }
        });
    }
}
#endif
