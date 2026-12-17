using UnityEngine;
using UnityEngine.EventSystems;

namespace VNEngine
{
    // Opens and closes the in-game settings menu. The story is frozen while it is open: time stops,
    // and dialogue input is ignored (see BlocksDialogueInput). Music keeps playing so that volume
    // changes can be heard.
    public class Pause : MonoBehaviour
    {
        public static Pause pause;

        public GameObject pause_menu;   // A Settings Menu. Must be assigned for pausing to work

        public string toggle_pause_key = "Cancel";

        [HideInInspector]
        public bool paused = false;

        private bool waiting_for_submit_release;
        private GameObject previous_selection;

        // True while key presses must not reach the conversation. That includes the press that closed
        // the menu, until it is released, or it would also advance the dialogue.
        public static bool BlocksDialogueInput
        {
            get
            {
                if (pause == null) return false;
                if (pause.paused) return true;
                if (pause.waiting_for_submit_release && !LegacyInputCompat.GetButton("Submit"))
                    pause.waiting_for_submit_release = false;
                return pause.waiting_for_submit_release;
            }
        }

        void Awake()
        {
            pause = this;
            AudioListener.pause = false;
        }

        // Leaving the scene with the menu open must not leave the next one frozen
        void OnDestroy()
        {
            if (paused)
                Time.timeScale = 1;
            if (pause == this)
                pause = null;
        }

        public void Toggle_Pause()
        {
            if (paused)
                ResumeGame();
            else
                PauseGame();
        }

        public void PauseGame()
        {
            if (paused || pause_menu == null) return;

            paused = true;
            Time.timeScale = 0;
            if (VNSceneManager.scene_manager != null)
                VNSceneManager.scene_manager.Stop_Fast_Forward();

            previous_selection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            pause_menu.transform.SetAsLastSibling(); // in front of everything else on the canvas
            pause_menu.SetActive(true);
            KeepSelectionInMenu();
        }

        public void ResumeGame()
        {
            if (!paused) return;

            paused = false;
            waiting_for_submit_release = true;
            Time.timeScale = 1;
            if (pause_menu != null)
                pause_menu.SetActive(false);
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(previous_selection);
        }

        void Update()
        {
            if (LegacyInputCompat.GetButtonDown(toggle_pause_key))
            {
                var menu = pause_menu != null ? pause_menu.GetComponent<SettingsMenu>() : null;
                if (paused && menu != null && menu.CancelConfirmation())
                    return;
                if (paused || CanOpen())
                    Toggle_Pause();
            }

            if (paused)
                KeepSelectionInMenu();
        }

        // Keyboard and gamepad navigation can wander to a choice behind the menu, and submit it
        private void KeepSelectionInMenu()
        {
            var events = EventSystem.current;
            if (events == null || pause_menu == null) return;

            var selected = events.currentSelectedGameObject;
            if (selected != null && selected.activeInHierarchy && selected.transform.IsChildOf(pause_menu.transform))
                return;

            var menu = pause_menu.GetComponent<SettingsMenu>();
            events.SetSelectedGameObject(menu != null ? menu.DefaultSelection : null);
        }

        private static bool CanOpen()
        {
            // Escape closes an open panel (quit dialog, phone) before it opens the menu
            if (ClickOutsideToClose.AnyOpenThisFrame) return false;

            var home = HomeCutsceneController.Instance;
            if (home != null && home.IsCutscenePlaying) return false;

            return FindAnyObjectByType<FivePositionsGameManager>() == null;
        }
    }
}
