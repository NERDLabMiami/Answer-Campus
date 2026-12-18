using UnityEngine;
using VNEngine;

public class NodeFootballInvite : Node
{
    public Character character;

    public override void Run_Node()
    {
        FootballInvites.RecordInvite(character);
        Finish_Node();
    }

    public override void Finish_Node()
    {
        StopAllCoroutines();
        base.Finish_Node();
    }
}
