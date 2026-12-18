#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using FMOD.Studio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VNEngine;

namespace AnswerCampus.Simulation
{
    // Checks that the Home alarm clock and mascot agree with what the player can do (class in the
    // morning, the game in the afternoon), run by HomeGameDayTests in Assets/Tests/Simulation.
    // Each throws on failure.
    public static class HomeGameDayChecks
    {
        private const string HomeMusic = "event:/MX_HomeDorm";
        private const string GameMusic = "event:/MX_GameDay";

        private static readonly string[] FloatKeys = { "CP_Week", "CP_DayOffset", "CP_DayPhase" };
        private static readonly string[] IntKeys = { "CP_HomeInitialized", "CP_SkippedClass", "CP_ClassAttendedThisWeek" };
        private static readonly string[] StringKeys = { "CP_FootballSchedule", "registryLocationNames", "lockableLocationNames" };

        private static HomeCutsceneController _home;
        private static Button Clock => _home.goToClassButton;
        private static Button Mascot => _home.mascotAnimator.GetComponent<Button>();

        private static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("Check failed: " + what);
        }

        public static IEnumerator Morning() => Isolated(MorningSteps());
        public static IEnumerator GameAfternoon() => Isolated(GameAfternoonSteps());
        public static IEnumerator NoGame() => Isolated(NoGameSteps());
        public static IEnumerator Music() => Isolated(MusicSteps());

        private static IEnumerator MorningSteps()
        {
            foreach (bool gameWeek in new[] { true, false })
            {
                string when = gameWeek ? " (game week)" : " (other week)";
                yield return GoHome(dayPhase: 0, game: gameWeek);
                Check(Ringing(_home.alarmClockAnimator) && Clock.interactable, "clock rings for class" + when);
                Check(!Ringing(_home.mascotAnimator) && !Mascot.interactable, "mascot is only decoration" + when);
                Check(!ShuttleOpen(), "shuttle is closed" + when);
                Check(MusicName() == HomeMusic, "dorm music plays" + when);

                Hover(Mascot);
                Check(!Highlighted(Mascot) && !Highlighted(Clock), "hovering over the mascot highlights nothing" + when);
                Click(Mascot);
                yield return null;
                Check(!Open(_home.gameDayModal) && !Open(_home.alarmModal), "clicking the mascot does nothing" + when);

                Click(Clock);
                yield return new WaitForSecondsRealtime(.3f);
                Check(Open(_home.alarmModal) && !Open(_home.gameDayModal), "clock opens the class modal" + when);
                Check(!Ringing(_home.alarmClockAnimator), "answering the clock stops the ringing" + when);

                Click(YesButton(_home.alarmModal));
                yield return WaitForScene("Lecture Hall");
                Check(StatsManager.Get_Boolean_Stat("ClassAttendedThisWeek"), "class counts as attended" + when);
            }
        }

        private static IEnumerator GameAfternoonSteps()
        {
            yield return GoHome(dayPhase: 1, game: true);
            Check(Ringing(_home.alarmClockAnimator) && Clock.interactable, "clock rings for the game");
            Check(Ringing(_home.mascotAnimator) && Mascot.interactable, "mascot buzzes for the game");
            Check(ShuttleOpen(), "shuttle is open");
            Hover(Mascot);
            Check(Highlighted(Mascot) && !Highlighted(Clock), "only the mascot highlights");
            Hover(Mascot, false);
            Hover(Clock);
            Check(Highlighted(Clock) && !Highlighted(Mascot), "only the clock highlights");
            Hover(Clock, false);

            foreach (var target in new[] { Mascot, Clock })
            {
                Click(target);
                yield return new WaitForSecondsRealtime(.3f);
                Check(Open(_home.gameDayModal) && !Open(_home.alarmModal), target.name + " opens the game modal");
                Check(_home.gameDayDescriptionText.text.Contains("shuttle"), "modal mentions the shuttle");
                Check(!Ringing(_home.alarmClockAnimator) && !Ringing(_home.mascotAnimator), "ringing stops");
                Click(_home.dismissGameDayButton);
                yield return null;
                yield return null;
                Check(!Open(_home.gameDayModal), "No closes the modal");
            }

            Click(Clock);
            yield return null;
            Click(_home.goToCheerButton);
            string visited = "";
            void Loaded(Scene scene, LoadSceneMode mode) => visited += scene.name + ";";
            SceneManager.sceneLoaded += Loaded;
            try
            {
                yield return WaitForScene("Cheer");
                yield return new WaitForSecondsRealtime(1.5f);
                Check(visited == "Cheer;", "Yes goes to the game and nowhere else, went to " + visited);
            }
            finally { SceneManager.sceneLoaded -= Loaded; }

            yield return GoHome(dayPhase: 1, game: true, mascot: false);
            Check(!_home.mascotAnimator.gameObject.activeInHierarchy, "mascot is hidden until earned");
            Check(Ringing(_home.alarmClockAnimator), "clock rings without the mascot");
            Click(Clock);
            yield return null;
            Check(Open(_home.gameDayModal), "clock opens the game modal without the mascot");
        }

        private static IEnumerator NoGameSteps()
        {
            foreach (bool played in new[] { true, false })
            {
                string when = played ? " (game played)" : " (no game)";
                yield return GoHome(dayPhase: 1, game: played, played: played);
                Check(!Ringing(_home.alarmClockAnimator) && !Clock.interactable, "clock is quiet" + when);
                Check(!Ringing(_home.mascotAnimator) && !Mascot.interactable, "mascot is quiet" + when);
                Check(!ShuttleOpen(), "shuttle is closed" + when);
                Check(MusicName() == HomeMusic, "dorm music plays" + when);
                _home.ShowGameDayModal();
                yield return null;
                Check(!Open(_home.gameDayModal), "no game modal" + when);
            }
        }

        private static IEnumerator MusicSteps()
        {
            var audio = FMODAudioManager.Instance;
            yield return GoHome(dayPhase: 1, game: true);
            yield return new WaitForSecondsRealtime(2f);
            Check(MusicName() == GameMusic, "SPEED plays when the game is open");
            audio.currentMusic.getPlaybackState(out var state);
            Check(state == PLAYBACK_STATE.PLAYING, "SPEED is audible");

            Click(Clock);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(MusicName() == HomeMusic, "answering the clock brings back the dorm music");

            // Studying borrows the music too, and must give back the dorm's
            audio.PlayMusicOnce(_home.gameDayMusic, 0f);
            yield return new WaitForSecondsRealtime(.3f);
            audio.PushMusic(FMODUnity.RuntimeManager.PathToEventReference("event:/Study"), 0f);
            yield return new WaitForSecondsRealtime(.3f);
            Check(MusicName() == "event:/Study", "study music replaces SPEED");
            audio.PopMusic(0f);
            yield return new WaitForSecondsRealtime(.3f);
            Check(MusicName() == HomeMusic, "dorm music returns after studying");

            audio.PlayMusicOnce(_home.gameDayMusic, 0f);
            yield return new WaitForSecondsRealtime(.3f);
            Check(MusicName() == GameMusic, "SPEED plays again");
            audio.currentMusic.setTimelinePosition(32500);
            yield return new WaitForSecondsRealtime(3f);
            Check(MusicName() == HomeMusic, "dorm music returns when SPEED ends");
            audio.currentMusic.getPlaybackState(out state);
            Check(state == PLAYBACK_STATE.PLAYING, "dorm music is audible");
        }

        private static IEnumerator GoHome(int dayPhase, bool game, bool played = false, bool mascot = true)
        {
            const int week = 3;
            StatsManager.boolean_stats = new Dictionary<string, bool>
            {
                ["HomeInitialized"] = true,
                ["ClassAttendedThisWeek"] = dayPhase == 1,
                ["Achievement_mascot"] = mascot,
                ["HomeObject_Revealed_Mascot"] = mascot,
            };
            StatsManager.numbered_stats = new Dictionary<string, float>
            {
                ["Week"] = week, ["DayPhase"] = dayPhase, ["DayOffset"] = 0,
            };
            var schedule = new FootballGameListWrapper { games = new List<FootballGame>() };
            schedule.games.Add(new FootballGame
            {
                week = game ? week : week + 2, opponent = new FootballTeam("Northport", "Grizzlies"), isHome = true, played = played,
            });
            StatsManager.string_stats = new Dictionary<string, string> { ["FootballSchedule"] = JsonUtility.ToJson(schedule) };

            SceneManager.LoadScene("Home");
            yield return null;
            yield return null;
            _home = HomeCutsceneController.Instance;
            float limit = Time.realtimeSinceStartup + 20;
            while (_home.IsCutscenePlaying && Time.realtimeSinceStartup < limit) yield return null;
            Check(!_home.IsCutscenePlaying, "arrived home");
            yield return new WaitForSecondsRealtime(.3f);
        }

        private static IEnumerator WaitForScene(string scene)
        {
            float limit = Time.realtimeSinceStartup + 20;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < limit) yield return null;
            Check(SceneManager.GetActiveScene().name == scene, "goes to " + scene + ", is in " + SceneManager.GetActiveScene().name);
        }

        private static bool ShuttleOpen() => MapAvailability.Build(new MapAvailability.Context
        {
            currentWeek = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("Week")),
            dayPhase = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("DayPhase")),
        })["Cheer"].interactable;

        private static bool Ringing(Animator animator) =>
            animator.isActiveAndEnabled && animator.GetCurrentAnimatorStateInfo(0).IsName("Alarm Clock Ringing");

        private static bool Open(CanvasGroup modal) => modal.gameObject.activeInHierarchy;

        private static Button YesButton(CanvasGroup modal) =>
            Array.Find(modal.GetComponentsInChildren<Button>(), b => b.name == "Yes");

        private static bool Highlighted(Button button) => button.image.overrideSprite != button.image.sprite;

        // Reaches every parent, as the real pointer does
        private static void Hover(Button button, bool enter = true)
        {
            var pointer = new PointerEventData(EventSystem.current);
            for (var t = button.transform; t != null; t = t.parent)
            {
                if (enter) ExecuteEvents.Execute(t.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                else ExecuteEvents.Execute(t.gameObject, pointer, ExecuteEvents.pointerExitHandler);
            }
        }

        private static void Click(Button button) =>
            ExecuteEvents.ExecuteHierarchy(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);

        private static string MusicName()
        {
            var music = FMODAudioManager.Instance.currentMusic;
            if (!music.isValid()) return "";
            music.getDescription(out var description);
            description.getPath(out string path);
            return path;
        }

        // Puts the developer's own stats and checkpoint back afterwards.
        private static IEnumerator Isolated(IEnumerator steps)
        {
            var booleans = StatsManager.boolean_stats;
            var numbers = StatsManager.numbered_stats;
            var strings = StatsManager.string_stats;
            var restore = new List<Action>();
            foreach (var key in FloatKeys) Remember(key, PlayerPrefs.GetFloat(key), PlayerPrefs.SetFloat);
            foreach (var key in IntKeys) Remember(key, PlayerPrefs.GetInt(key), PlayerPrefs.SetInt);
            foreach (var key in StringKeys) Remember(key, PlayerPrefs.GetString(key), PlayerPrefs.SetString);

            void Remember<T>(string key, T value, Action<string, T> set)
            {
                if (PlayerPrefs.HasKey(key)) restore.Add(() => set(key, value));
                else restore.Add(() => PlayerPrefs.DeleteKey(key));
            }

            try
            {
                while (!FMODUnity.RuntimeManager.HaveAllBanksLoaded) yield return null;
                // Nested steps run here, so that a failure in one still restores everything
                var stack = new Stack<IEnumerator>();
                stack.Push(steps);
                while (stack.Count > 0)
                {
                    if (!stack.Peek().MoveNext()) stack.Pop();
                    else if (stack.Peek().Current is IEnumerator nested && !(nested is CustomYieldInstruction)) stack.Push(nested);
                    else yield return stack.Peek().Current;
                }
            }
            finally
            {
                FMODAudioManager.Instance.StopAllAudio(0);
                StatsManager.boolean_stats = booleans;
                StatsManager.numbered_stats = numbers;
                StatsManager.string_stats = strings;
                foreach (var action in restore) action();
                PlayerPrefs.Save();
            }
        }
    }
}
#endif
