using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;          // Optional, only used if you wire phoneButtonImage
using VNEngine;

public class Home : MonoBehaviour
{
    [Header("Phone UI Root (inactive until opened)")]
    public GameObject phone;

    [Header("Scene-Load Cutscene")]
    public HomeCutsceneController cutsceneController;

    [Header("Home Objects")]
    public List<HomeObject> homeObjects;

    [Header("Menu Button Indicator")]
    public Animator phoneButtonAnimator;          // Animator on the MENU button, not the Phone GO

    // Optional: if you want the icon to swap too (you already have these sprites)
    public Image phoneButtonImage;                // Image on the MENU button (optional)
    public Sprite phoneNewMessages;               // Optional
    public Sprite phoneNoNewMessages;             // Optional

    private const string TRIG_NOTIFY  = "notification";
    private const string TRIG_DEFAULT = "default";
    private bool? _shownHasNew;

    private void OnEnable()
    {
        _shownHasNew = null; // the animator resets when it's disabled
        TextThreads.Changed += RefreshPhoneButtonIndicator;
        RefreshPhoneButtonIndicator();
        RefreshHomeObjects();
    }

    private void OnDisable()
    {
        TextThreads.Changed -= RefreshPhoneButtonIndicator;
    }

    public void RefreshHomeObjects()
    {
        if (cutsceneController != null && cutsceneController.IsCutscenePlaying) return;
        if (homeObjects == null) return;
        foreach (var obj in homeObjects)
        {
            if (obj != null) obj.Refresh();
        }
    }

    private void RefreshPhoneButtonIndicator()
    {
        bool hasNew = PhoneIndicator.NeedsAttention();
        if (_shownHasNew == hasNew) return;
        _shownHasNew = hasNew;

        if (phoneButtonImage != null)
            phoneButtonImage.sprite = hasNew ? phoneNewMessages : phoneNoNewMessages;

        if (phoneButtonAnimator != null)
        {
            Debug.Log($"[PHONE] Has New: {hasNew}");
            phoneButtonAnimator.SetTrigger(hasNew ? TRIG_NOTIFY : TRIG_DEFAULT);
            
        }
    }

    // Wire the menu button OnClick to this
    public void OpenPhone()
    {
        // Opening the phone clears new-contact/agenda activity (Phone.OnEnable). The button only
        // settles once every message has been read. Owed replies only show in the friends list.
        if (phone != null)
            phone.SetActive(true);
        RefreshPhoneButtonIndicator();
    }

    public void Quit()
    {
        FMODAudioManager.Instance.StopMusic();
        SceneManager.LoadScene("Main");
    }
}
