using System.Collections.Generic;
using UnityEngine;
using VNEngine;

[System.Serializable]
public class FootballPostGameConversation
{
    public Character character;
    public ConversationManager conversation;
}

// Plays the post-game conversation of whoever was invited most recently for this game. If none of
// those is left, someone from the bleachers who hasn't had theirs yet; otherwise the repeatable one.
public class CharacterFootballRouterNode : Node
{
    [SerializeField] List<FootballPostGameConversation> firstTimeConversations;
    [SerializeField] ConversationManager repeatablePostGameFallback;

    public override void Run_Node()
    {
        int gameWeek = (int)StatsManager.Get_Numbered_Stat("Week");
        var entries = new List<FootballPostGameConversation>();
        var candidates = new List<FootballInvites.PostGameCandidate>();
        foreach (var entry in firstTimeConversations)
        {
            if (entry.conversation == null) continue;
            entries.Add(entry);
            candidates.Add(FootballInvites.CandidateFor(entry.character, gameWeek));
        }

        go_to_next_node = false;
        int pick = FootballInvites.PickPostGame(candidates);
        if (pick >= 0)
        {
            FootballInvites.MarkPostGameSeen(entries[pick].character);
            entries[pick].conversation.Start_Conversation();
        }
        else if (repeatablePostGameFallback != null)
        {
            repeatablePostGameFallback.Start_Conversation();
        }
        Finish_Node();
    }
}
