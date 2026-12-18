using System.Collections.Generic;
using System.Linq;
using VNEngine;

// Football game invites: who was invited, for which game, who sat in the bleachers, and which
// post-game conversation plays. All the invite stats are named here.
public static class FootballInvites
{
    public struct PostGameCandidate
    {
        public bool activeInvite; // invited for the game just played
        public int inviteOrder;   // higher = invited more recently
        public bool inBleachers;  // has sat in the bleachers at a game
        public bool seen;         // post-game conversation already played
    }

    const string InviteCounter = "football_invite_counter";

    static string Key(Character c, string suffix) => c.ToString().ToLower() + "_football_" + suffix;

    public static bool Accepted(Character c) => StatsManager.Get_Boolean_Stat(Key(c, "invite_accepted"));

    public static void RecordInvite(Character c)
    {
        StatsManager.Set_Boolean_Stat(Key(c, "invite_accepted"), true);
        StatsManager.Set_Numbered_Stat(Key(c, "invite_week"), StatsManager.Get_Numbered_Stat("Week"));
        float order = (StatsManager.Numbered_Stat_Exists(InviteCounter) ? StatsManager.Get_Numbered_Stat(InviteCounter) : 0) + 1;
        StatsManager.Set_Numbered_Stat(InviteCounter, order);
        StatsManager.Set_Numbered_Stat(Key(c, "invite_order"), order);
    }

    static int InviteWeek(Character c) =>
        StatsManager.Numbered_Stat_Exists(Key(c, "invite_week")) ? (int)StatsManager.Get_Numbered_Stat(Key(c, "invite_week")) : 0;

    static int InviteOrder(Character c) =>
        StatsManager.Numbered_Stat_Exists(Key(c, "invite_order")) ? (int)StatsManager.Get_Numbered_Stat(Key(c, "invite_order")) : 0;

    // An invite is for the first game on or after the week it was made. Invites from saves made
    // before invite weeks were recorded have week 0 and are never active.
    public static bool IsActiveFor(Character c, int gameWeek) =>
        Accepted(c) && IsInviteForGame(InviteWeek(c), gameWeek, FootballScheduler.GetAllGames().Select(g => g.week));

    public static bool IsInviteForGame(int inviteWeek, int gameWeek, IEnumerable<int> scheduledWeeks) =>
        inviteWeek > 0 && inviteWeek <= gameWeek && !scheduledWeeks.Any(w => w >= inviteWeek && w < gameWeek);

    public static void MarkInBleachers(Character c) => StatsManager.Set_Boolean_Stat(Key(c, "in_bleachers"), true);
    public static bool WasInBleachers(Character c) => StatsManager.Get_Boolean_Stat(Key(c, "in_bleachers"));

    // The last game played: its week, whether it was against the rival, and who sat in the bleachers.
    // Storing weeks rather than flags means nothing has to be cleared before the next game.
    public const string LastGameWeekStat = "LastGame_Week";
    public const string LastGameRivalStat = "LastGame_Rival";

    public static void RecordLastGame(int week, bool rival)
    {
        StatsManager.Set_Numbered_Stat(LastGameWeekStat, week);
        StatsManager.Set_Boolean_Stat(LastGameRivalStat, rival);
    }

    static int LastGameWeek() =>
        StatsManager.Numbered_Stat_Exists(LastGameWeekStat) ? (int)StatsManager.Get_Numbered_Stat(LastGameWeekStat) : 0;

    public static void MarkAtGame(Character c, int week) => StatsManager.Set_Numbered_Stat(Key(c, "last_game_week"), week);

    public static bool WasAtLastGame(Character c)
    {
        int last = LastGameWeek();
        return last > 0 && StatsManager.Numbered_Stat_Exists(Key(c, "last_game_week"))
            && (int)StatsManager.Get_Numbered_Stat(Key(c, "last_game_week")) == last;
    }

    public static bool LastGameWasRival() => LastGameWeek() > 0 && StatsManager.Get_Boolean_Stat(LastGameRivalStat);

    // True the week after the last game (games are on Saturday, so this is the following week of class).
    public static bool LastGameWasLastWeek() =>
        LastGameWeek() > 0 && (int)StatsManager.Get_Numbered_Stat("Week") == LastGameWeek() + 1;

    public static bool PostGameSeen(Character c) => StatsManager.Get_Boolean_Stat(Key(c, "post_game_seen"));
    public static void MarkPostGameSeen(Character c) => StatsManager.Set_Boolean_Stat(Key(c, "post_game_seen"), true);

    public static PostGameCandidate CandidateFor(Character c, int gameWeek) => new PostGameCandidate
    {
        activeInvite = IsActiveFor(c, gameWeek),
        inviteOrder = InviteOrder(c),
        inBleachers = WasInBleachers(c),
        seen = PostGameSeen(c)
    };

    // The latest active invite whose conversation hasn't played; otherwise the first character
    // from the bleachers whose conversation hasn't played; otherwise -1.
    public static int PickPostGame(IReadOnlyList<PostGameCandidate> candidates)
    {
        int best = -1;
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (c.seen || !c.activeInvite) continue;
            if (best < 0 || c.inviteOrder > candidates[best].inviteOrder) best = i;
        }
        if (best >= 0) return best;

        for (int i = 0; i < candidates.Count; i++)
            if (!candidates[i].seen && candidates[i].inBleachers) return i;
        return -1;
    }
}
