#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VNEngine;

namespace AnswerCampus.Simulation
{
    // Checks for volume, the in-game menu and conversation music, run by AudioMenuTests in
    // Assets/Tests/Simulation (that assembly can't reference this one directly).
    // Each throws on failure.
    public static class AudioMenuChecks
    {
        private static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("Check failed: " + what);
        }

        private static float BusVolume(string path)
        {
            Check(RuntimeManager.StudioSystem.getBus(path, out var bus) == FMOD.RESULT.OK, "bus exists: " + path);
            bus.getVolume(out float volume);
            return volume;
        }

        private static string EventName(EventInstance instance)
        {
            if (!instance.isValid()) return "";
            instance.getDescription(out var description);
            description.getPath(out string path);
            return path;
        }

        private static float Parameter(EventInstance instance, string name)
        {
            Check(instance.getParameterByName(name, out float value) == FMOD.RESULT.OK, "event has parameter " + name);
            return value;
        }

        public static IEnumerator Volume()
        {
            yield return new WaitUntil(() => RuntimeManager.HaveAllBanksLoaded);
            float limit = Time.realtimeSinceStartup + 20;
            while (GameAudioSettings.StartupFade < 1 && Time.realtimeSinceStartup < limit) yield return null;
            Check(GameAudioSettings.StartupFade == 1, "audio fades in at launch");
            float master = GameAudioSettings.Master, music = GameAudioSettings.Music, effects = GameAudioSettings.Effects;
            try
            {
                GameAudioSettings.Master = .5f;
                GameAudioSettings.Music = .25f;
                GameAudioSettings.Effects = .75f;
                CheckVolumes();
                Check(Mathf.Approximately(AudioListener.volume, .5f), "Unity audio follows master");

                GameAudioSettings.StartupFade = .5f;
                Check(Mathf.Approximately(BusVolume(GameAudioSettings.MasterBus), .25f), "fade scales the master bus");
                Check(Mathf.Approximately(GameAudioSettings.Master, .5f), "fade leaves the setting alone");
                GameAudioSettings.StartupFade = 1;
                CheckVolumes();

                GameAudioSettings.Muted = true;
                Check(BusVolume(GameAudioSettings.MasterBus) == 0, "mute silences FMOD");
                GameAudioSettings.Muted = false;

                PlayerPrefs.SetString("AudioMenuChecks", "x");
                GameAudioSettings.DeleteAllPrefsExceptVolume();
                Check(!PlayerPrefs.HasKey("AudioMenuChecks"), "new game clears other prefs");
                GameAudioSettings.Apply();
                CheckVolumes();
            }
            finally
            {
                GameAudioSettings.StartupFade = 1;
                GameAudioSettings.Muted = false;
                GameAudioSettings.Master = master;
                GameAudioSettings.Music = music;
                GameAudioSettings.Effects = effects;
            }
        }

        private static void CheckVolumes()
        {
            Check(Mathf.Approximately(BusVolume(GameAudioSettings.MasterBus), .5f), "master bus");
            Check(Mathf.Approximately(BusVolume(GameAudioSettings.MusicBus), .25f), "music bus");
            Check(Mathf.Approximately(BusVolume(GameAudioSettings.EffectsBus), .75f), "effects bus");
        }

        public static IEnumerator ConversationMusic()
        {
            yield return new WaitUntil(() => RuntimeManager.HaveAllBanksLoaded);
            var audio = FMODAudioManager.Instance;
            var location = RuntimeManager.PathToEventReference("event:/MX_DiningHall");
            var theme = RuntimeManager.PathToEventReference("event:/Conversation/Picnic");
            audio.StopAllAudio(0);
            yield return null;

            audio.PlayMusic(location, .1f);
            audio.SetDrums(2);
            yield return null;
            var locationInstance = audio.currentMusic;
            Check(EventName(locationInstance) == "event:/MX_DiningHall", "location music plays");
            Check(Parameter(locationInstance, "CharacterDrumSelection") == 2, "drums set");

            audio.PlayConversationMusic(theme, FMODAudioManager.MusicPhase.Opening, .1f);
            yield return new WaitForSecondsRealtime(.4f);
            var themeInstance = audio.currentMusic;
            Check(EventName(themeInstance) == "event:/Conversation/Picnic", "theme plays");
            yield return new WaitForSecondsRealtime(1.5f);
            PLAYBACK_STATE state = PLAYBACK_STATE.STOPPED;
            if (locationInstance.isValid()) locationInstance.getPlaybackState(out state);
            Check(state == PLAYBACK_STATE.STOPPED, "location music and drums stopped");

            foreach (var phase in new[] { FMODAudioManager.MusicPhase.Conflict, FMODAudioManager.MusicPhase.Resolution })
            {
                audio.PlayConversationMusic(theme, phase, .1f);
                yield return new WaitForSecondsRealtime(2f);
                Check(audio.currentMusic.handle == themeInstance.handle, "same theme instance in " + phase);
                Check(Parameter(themeInstance, "Phase") == (int)phase, "phase is " + phase);
                themeInstance.getPlaybackState(out state);
                Check(state == PLAYBACK_STATE.PLAYING, "theme still playing in " + phase);
            }

            audio.StopConversationMusic(.1f);
            yield return new WaitForSecondsRealtime(.4f);
            Check(EventName(audio.currentMusic) == "event:/MX_DiningHall", "location music returns");
            Check(Parameter(audio.currentMusic, "CharacterDrumSelection") == 2, "with the same drums");

            // Restarting music while it is still fading out, as when revisiting a location
            audio.FadeOutMusic(.5f);
            audio.PlayMusic(location, .1f);
            yield return new WaitForSecondsRealtime(.8f);
            audio.currentMusic.getPlaybackState(out state);
            Check(state == PLAYBACK_STATE.PLAYING, "music restarts mid-fade");
            audio.StopAllAudio(0);
        }

        public static IEnumerator Menu()
        {
            // Simulated keys must arrive even when the editor window isn't focused
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var editorInput = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.EnableDevice(keyboard);
            try
            {
                var steps = MenuSteps(keyboard);
                while (steps.MoveNext()) yield return steps.Current;
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = editorInput;
            }
        }

        private static IEnumerator MenuSteps(Keyboard keyboard)
        {
            SceneManager.LoadScene("Dining Hall");
            yield return null;
            Check(Pause.pause != null && Pause.pause.pause_menu != null, "location has a menu");

            // Wait for a dialogue line to be on screen
            float limit = Time.realtimeSinceStartup + 20;
            while (!(CurrentNode() is DialogueNode) && Time.realtimeSinceStartup < limit) yield return null;
            Check(CurrentNode() is DialogueNode, "dialogue started");

            yield return Press(keyboard, Key.Escape);
            Check(Pause.pause.paused && Pause.pause.pause_menu.activeInHierarchy,
                $"Escape opens the menu (panel already open: {ClickOutsideToClose.AnyOpenThisFrame})");
            var conversation = VNSceneManager.current_conversation;
            int node = conversation.cur_node;
            string stats = Stats();

            yield return Press(keyboard, Key.Escape);
            Check(!Pause.pause.paused && Time.timeScale == 1, "Escape closes the menu");
            yield return Press(keyboard, Key.Escape);

            // Space and Enter belong to the menu: they press Back, and must not advance the story
            yield return Press(keyboard, Key.Space);
            Check(Same(conversation, node, stats), "Space in the menu leaves the story alone");
            if (!Pause.pause.paused) yield return Press(keyboard, Key.Escape);
            yield return Press(keyboard, Key.Enter);
            Check(Same(conversation, node, stats), "Enter in the menu leaves the story alone");
            if (!Pause.pause.paused) yield return Press(keyboard, Key.Escape);

            var menu = Pause.pause.pause_menu.GetComponent<SettingsMenu>();
            Check(menu.returnToDormButton.gameObject.activeSelf && menu.quitButton.gameObject.activeSelf, "both ways to quit are offered");
            menu.quitButton.onClick.Invoke();
            Check(menu.confirmPanel.activeSelf, "quitting asks first");
            yield return Press(keyboard, Key.Escape);
            Check(!menu.confirmPanel.activeSelf && Pause.pause.paused, "Escape cancels the question, not the menu");

            float volume = GameAudioSettings.Music;
            menu.musicSlider.value = .3f;
            Check(Mathf.Approximately(BusVolume(GameAudioSettings.MusicBus), .3f), "slider changes FMOD volume");
            menu.musicSlider.value = volume;

            menu.backButton.onClick.Invoke();
            yield return null;
            Check(Same(conversation, node, stats) && Time.timeScale == 1, "story unchanged after closing");

            // The story still works afterwards
            yield return Press(keyboard, Key.Space);
            yield return Press(keyboard, Key.Space);
            Check(VNSceneManager.current_conversation != conversation || conversation.cur_node != node, "Space advances again");

            Pause.pause.PauseGame();
            menu.quitButton.onClick.Invoke();
            menu.confirmYes.onClick.Invoke();
            yield return null;
            yield return null;
            Check(SceneManager.GetActiveScene().name == "Main" && Time.timeScale == 1, "quits to the main menu, unpaused");
        }

        private static Node CurrentNode()
        {
            var conversation = VNSceneManager.current_conversation;
            return conversation != null && conversation.active ? conversation.Get_Current_Node() : null;
        }

        private static bool Same(ConversationManager conversation, int node, string stats) =>
            VNSceneManager.current_conversation == conversation && conversation.cur_node == node && Stats() == stats;

        private static string Stats() =>
            string.Join(";", StatsManager.boolean_stats.Select(s => s.Key + s.Value)) +
            string.Join(";", StatsManager.numbered_stats.Select(s => s.Key + s.Value)) +
            string.Join(";", StatsManager.string_stats.Select(s => s.Key + s.Value));

        // Held for a few frames, like a real key press
        private static IEnumerator Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            for (int i = 0; i < 5; i++) yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            for (int i = 0; i < 3; i++) yield return null;
        }
    }
}
#endif
