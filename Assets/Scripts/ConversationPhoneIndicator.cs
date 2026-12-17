using System;
using UnityEngine;
using VNEngine;

/// <summary>Whether a phone button should be asking for attention. Shared by Home and conversations.</summary>
public static class PhoneIndicator
{
    // Set by NodeContact and NodeEvent, cleared when the phone opens. Messages don't use it.
    public const string NewActivityStat = "PhoneHasNewActivity";

    /// <summary>Raised whenever the new-activity flag is set or cleared.</summary>
    public static event Action ActivityChanged;

    public static void SetNewActivity(bool value)
    {
        StatsManager.Set_Boolean_Stat(NewActivityStat, value);
        ActivityChanged?.Invoke();
    }

    /// <summary>True only for things the player hasn't seen yet.</summary>
    public static bool NeedsAttention() =>
        StatsManager.Get_Boolean_Stat(NewActivityStat) || TextThreads.AnyUnread();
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
        PhoneIndicator.ActivityChanged += Refresh;
        Refresh();
    }

    void OnDisable()
    {
        VNEngine.UIManager.OnNodeCompleted -= Refresh;
        TextThreads.Changed -= Refresh;
        PhoneIndicator.ActivityChanged -= Refresh;
    }

    void Refresh()
    {
        if (phoneButtonAnimator == null) return;
        bool hasNew = PhoneIndicator.NeedsAttention();
        if (_shown == hasNew) return;
        _shown = hasNew;
        phoneButtonAnimator.SetTrigger(hasNew ? "notification" : "default");
    }
}
