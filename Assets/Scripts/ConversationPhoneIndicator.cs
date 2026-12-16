using UnityEngine;
using VNEngine;

/// <summary>Whether a phone button should be asking for attention. Shared by Home and conversations.</summary>
public static class PhoneIndicator
{
    // Set by NodeContact and NodeEvent, cleared when the phone opens. Messages don't use it.
    public const string NewActivityStat = "PhoneHasNewActivity";

    public static bool NeedsAttention(bool canReply) =>
        StatsManager.Get_Boolean_Stat(NewActivityStat) || TextThreads.AnyNeedAttention(includeOwedReply: canReply);
}

/// <summary>Drives the phone button's animation during conversations.</summary>
public class ConversationPhoneIndicator : MonoBehaviour
{
    public Animator phoneButtonAnimator;
    private bool? _shown;

    void OnEnable()
    {
        _shown = null; // the animator resets when it's disabled
        VNEngine.UIManager.OnNodeCompleted += Refresh;
        TextThreads.Changed += Refresh;
        Refresh();
    }

    void OnDisable()
    {
        VNEngine.UIManager.OnNodeCompleted -= Refresh;
        TextThreads.Changed -= Refresh;
    }

    void Refresh()
    {
        if (phoneButtonAnimator == null) return;
        bool hasNew = PhoneIndicator.NeedsAttention(canReply: false);
        if (_shown == hasNew) return;
        _shown = hasNew;
        phoneButtonAnimator.SetTrigger(hasNew ? "notification" : "default");
    }
}
