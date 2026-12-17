using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VNEngine;

/// The settings modal: volume sliders, shared by the main menu and the game. When a Pause component
/// opens it in game, it also offers ways to leave.
public class SettingsMenu : MonoBehaviour
{
    [Header("Volume")]
    public Slider masterSlider;
    public Slider musicSlider;
    public Slider effectsSlider;

    [Header("Buttons")]
    public Button backButton;
    public Button returnToDormButton;
    public Button quitButton;

    [Header("Confirmation")]
    public GameObject confirmPanel;
    public TMP_Text confirmText;
    public Button confirmYes;
    public Button confirmNo;

    private System.Action _onConfirm;

    private bool InGame => Pause.pause != null && Pause.pause.pause_menu == gameObject;
    private static bool AtHome => SceneManager.GetActiveScene().name == "Home";

    public GameObject DefaultSelection =>
        confirmPanel.activeSelf ? confirmNo.gameObject : backButton.gameObject;

    void Awake()
    {
        masterSlider.onValueChanged.AddListener(v => GameAudioSettings.Master = v);
        musicSlider.onValueChanged.AddListener(v => GameAudioSettings.Music = v);
        effectsSlider.onValueChanged.AddListener(v => GameAudioSettings.Effects = v);

        backButton.onClick.AddListener(() => { if (InGame) Pause.pause.ResumeGame(); });
        returnToDormButton.onClick.AddListener(() =>
            Confirm("Return to your dorm?\nUnsaved progress will be lost.", ReturnToDorm));
        quitButton.onClick.AddListener(() =>
            Confirm("Quit to the main menu?\nUnsaved progress will be lost.", QuitToMainMenu));
        confirmYes.onClick.AddListener(() => _onConfirm?.Invoke());
        confirmNo.onClick.AddListener(() => CancelConfirmation());
    }

    void OnEnable()
    {
        masterSlider.SetValueWithoutNotify(GameAudioSettings.Master);
        musicSlider.SetValueWithoutNotify(GameAudioSettings.Music);
        effectsSlider.SetValueWithoutNotify(GameAudioSettings.Effects);

        returnToDormButton.gameObject.SetActive(InGame && !AtHome);
        quitButton.gameObject.SetActive(InGame);
        confirmPanel.SetActive(false);

        // The main menu turns this on itself when it opens the modal
        if (InGame && TryGetComponent<CanvasGroup>(out var group))
            group.interactable = group.blocksRaycasts = true;
    }

    void OnDisable() => PlayerPrefs.Save();

    private void Confirm(string message, System.Action onConfirm)
    {
        confirmText.text = message;
        _onConfirm = onConfirm;
        confirmPanel.SetActive(true);
    }

    /// Returns true if there was a confirmation to cancel.
    public bool CancelConfirmation()
    {
        if (!confirmPanel.activeSelf) return false;
        confirmPanel.SetActive(false);
        return true;
    }

    private void ReturnToDorm()
    {
        Pause.pause.ResumeGame();
        MenuOptions.AbandonConversationToHome();
    }

    private void QuitToMainMenu()
    {
        Pause.pause.ResumeGame();
        if (!AtHome)
            HomeCutsceneController.RestoreDepartureSnapshot();
        LocationRouter.Go("Main");
    }
}
