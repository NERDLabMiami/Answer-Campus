using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using VNEngine;

public class HomeCutsceneController : MonoBehaviour
{
    [Header("Game Settings")]
    [Tooltip("The in-game semester year shown in all date labels (e.g. 2026).")]
    public int semesterYear = 2026;

    [Header("Overlay")]
    [Tooltip("Prefab spawned at runtime. Remove any placed CutsceneOverlay from the Home scene.")]
    public CutsceneOverlayController overlayPrefab;
    public float holdDuration = 5f;
    public bool  animateAllObjectsOnFirstDay = true;

    // Runtime instance — spawned from overlayPrefab in Awake
    private CutsceneOverlayController overlay;

    [Header("First Day")]
    [Tooltip("Optional wide-angle room sprite shown briefly after 'Move-In Day' fades out, before unpacking begins.")]
    public Sprite arrivalSprite;
    [Tooltip("Calendar component — SyncTimeOfDay() is called to apply day/night sprites.")]
    public Calendar calendar;
    [Tooltip("Button shown after unpacking. Player taps it to trigger the night transition and load orientation.")]
    public Button orientationButton;
    [Tooltip("How long to hold on the night room before fading to black for the Orientation label.")]
    public float nightViewDuration = 2f;
    [Tooltip("Scene loaded after the orientation overlay.")]
    public string orientationScene = "Student Center";
    [Tooltip("How long each home object takes to fade in during the first-day reveal.")]
    public float revealDuration = .2f;
    [Tooltip("Pause between each object fading in during the first-day reveal.")]
    public float pauseBetweenReveals = 3f;

    [Header("Morning Alarm")]
    [Tooltip("CanvasGroup wrapping the full alarm/morning modal UI.")]
    public CanvasGroup alarmModal;
    [Tooltip("Button that sends the player to class.")]
    public Button goToClassButton;
    [Tooltip("Button that dismisses the alarm and keeps the player home.")]
    public Button notYetButton;
    [Tooltip("Button that sends the player to the football game (shown on game days only).")]
    public Button goToGameButton;
    [Tooltip("Button that skips the game prompt and falls through to the class modal.")]
    public Button skipGameButton;
    [Tooltip("Scene name for the class location.")]
    public string classScene    = "Lecture Hall";
    [Tooltip("Scene name for the football game.")]
    public string footballScene = "Cheer";

    [Header("Alarm Clock")]
    [Tooltip("Animator on the Alarm Clock GameObject. Its Ringing bool is on in the morning (class) and while the game is open.")]
    public Animator alarmClockAnimator;
    [Tooltip("Animator on the Mascot GameObject. Its Ringing bool is on while the game is open.")]
    public Animator mascotAnimator;
    [Tooltip("Played once, in place of the room's music, when the player is home and the game is open.")]
    public FMODUnity.EventReference gameDayMusic;

    [Header("Game Day Modal")]
    public CanvasGroup gameDayModal;
    public TMPro.TMP_Text gameDayTitleText;
    public TMPro.TMP_Text gameDayDescriptionText;
    public Button goToCheerButton;
    public Button dismissGameDayButton;
    public string cheerScene = "Cheer";

    [Header("References")]
    public Home  home;
    public Image backgroundImage;
    [Tooltip("LocationData asset for the Home scene — supplies the building name shown on the arrival overlay.")]
    public LocationData homeLocationData;
    [Tooltip("Optional: the single CanvasGroup that is the parent of all HomeObjects.")]
    public CanvasGroup homeObjectsGroup;
    [Tooltip("The desk lamp Image — same component wired in Calendar.timeImages.")]
    public Image  lampImage;
    [Tooltip("The lamp-off sprite (same as spriteDay on the lamp timeImages entry).")]
    public Sprite lampOffSprite;

    // ── Stats constants ────────────────────────────────────────────────────────
    private const string STAT_HOME_INITIALIZED    = "HomeInitialized";
    private const string STAT_HOMECOMING_SHOWN    = "HomecomingShown";
    private const string STAT_MIDTERMS_SHOWN      = "HomeMidtermsShown";
    private const string STAT_FINALS_SHOWN        = "HomeFinalsShown";
    private const string STAT_CLASSES_START_SHOWN = "HomeClassesStartShown";
    private const string STAT_SKIPPED_CLASS       = "SkippedClass";
    private const string STAT_CLASS_ATTENDED      = "ClassAttendedThisWeek";
    private const string REVEAL_PREFIX            = "HomeObject_Revealed_";
    private const int    HOMECOMING_WEEK          = 9;

    // ── PlayerPrefs checkpoint prefix ──────────────────────────────────────────
    private const string CP_PREFIX = "CP_";

    // ── State ──────────────────────────────────────────────────────────────────
    public static HomeCutsceneController Instance { get; private set; }
    public bool IsCutscenePlaying { get; private set; }

    private bool   _orientationButtonPressed;
    private EventInfo? _pendingExam;

    // Called by Calendar when a required event (midterms/finals) is due this week.
    // After the arrival overlay, the player is asked to go take the exam or skip (and fail) it.
    public void QueueRequiredRedirect(EventInfo exam) { _pendingExam = exam; }

    private enum MorningChoice { None, GoToClass, SkipForNow, GoToCheer, DismissGameDay, TakeExam, SkipExam }
    private MorningChoice _morningChoice;

    // ══════════════════════════════════════════════════════════════════════════
    // Unity lifecycle
    // ══════════════════════════════════════════════════════════════════════════

    private void Awake()
    {
        Instance = this;
        SemesterHelper.SemesterYear = semesterYear;
        overlay = overlayPrefab != null ? Instantiate(overlayPrefab) : null;
        EnsureStatsPopulated();
    }

    private void Start()
    {
        overlay?.ShowImmediate();
        IsCutscenePlaying = true;
        if (orientationButton != null) orientationButton.gameObject.SetActive(false);
        alarmModal?.gameObject.SetActive(false);
        gameDayModal?.gameObject.SetActive(false);
        StartCoroutine(OrchestrateSceneLoad());
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Checkpoint — survives VNEngine save/load stat wipes
    // ══════════════════════════════════════════════════════════════════════════

    private static void WriteCheckpoint()
    {
        PlayerPrefs.SetFloat (CP_PREFIX + "Week",               StatsManager.Get_Numbered_Stat("Week"));
        PlayerPrefs.SetFloat (CP_PREFIX + "DayOffset",          StatsManager.Get_Numbered_Stat("DayOffset"));
        PlayerPrefs.SetFloat (CP_PREFIX + "DayPhase",           StatsManager.Get_Numbered_Stat("DayPhase"));
        PlayerPrefs.SetInt   (CP_PREFIX + "HomeInitialized",    StatsManager.Get_Boolean_Stat(STAT_HOME_INITIALIZED) ? 1 : 0);
        PlayerPrefs.SetInt   (CP_PREFIX + "SkippedClass",       StatsManager.Get_Boolean_Stat(STAT_SKIPPED_CLASS)    ? 1 : 0);
        PlayerPrefs.SetInt   (CP_PREFIX + "ClassAttendedThisWeek", StatsManager.Get_Boolean_Stat(STAT_CLASS_ATTENDED) ? 1 : 0);
        var schedule = StatsManager.Get_String_Stat("FootballSchedule");
        if (!string.IsNullOrEmpty(schedule))
            PlayerPrefs.SetString(CP_PREFIX + "FootballSchedule", schedule);
        PlayerPrefs.Save();
    }

    private static void ReadCheckpoint()
    {
        if (!PlayerPrefs.HasKey(CP_PREFIX + "Week")) return;
        StatsManager.Set_Numbered_Stat("Week",      PlayerPrefs.GetFloat(CP_PREFIX + "Week"));
        StatsManager.Set_Numbered_Stat("DayOffset", PlayerPrefs.GetFloat(CP_PREFIX + "DayOffset", 0f));
        StatsManager.Set_Numbered_Stat("DayPhase",  PlayerPrefs.GetFloat(CP_PREFIX + "DayPhase",  0f));
        StatsManager.Set_Boolean_Stat(STAT_HOME_INITIALIZED, PlayerPrefs.GetInt(CP_PREFIX + "HomeInitialized") == 1);
        StatsManager.Set_Boolean_Stat(STAT_SKIPPED_CLASS,    PlayerPrefs.GetInt(CP_PREFIX + "SkippedClass",          0) == 1);
        StatsManager.Set_Boolean_Stat(STAT_CLASS_ATTENDED,   PlayerPrefs.GetInt(CP_PREFIX + "ClassAttendedThisWeek", 0) == 1);
        var schedule = PlayerPrefs.GetString(CP_PREFIX + "FootballSchedule", "");
        if (!string.IsNullOrEmpty(schedule))
            StatsManager.Set_String_Stat("FootballSchedule", schedule);
    }

    // ── Departure snapshot — lets an in-conversation "Home" button abandon the conversation ──
    private static Checkpoint _departureSnapshot;
    private static List<string> _departureItems;
    // Phone state lives in PlayerPrefs, outside StatsManager. Without it, abandoning a conversation
    // un-sent its messages in the stats but left them in the thread, so replaying sent them twice.
    // Read markers are left out on purpose: what the player has read stays read.
    private static readonly string[] _departurePrefKeys = { "messages", "characterLocations" };
    private static string[] _departurePrefs;

    private static void TakeDepartureSnapshot()
    {
        _departureSnapshot = new Checkpoint(StatsManager.boolean_stats, StatsManager.numbered_stats, StatsManager.string_stats);
        _departureItems    = new List<string>(StatsManager.items);
        _departurePrefs    = System.Array.ConvertAll(_departurePrefKeys, k => PlayerPrefs.GetString(k, ""));
    }

    // Restores stats to how they were when the player left Home. Returns false if no snapshot exists.
    // restoreCharacterPins: the simulator passes false, so a conversation that dead-ends isn't
    // routed to again on every later visit.
    public static bool RestoreDepartureSnapshot(bool restoreCharacterPins = true)
    {
        if (_departureSnapshot == null) return false;
        bool activitySeen = !StatsManager.Get_Boolean_Stat(PhoneIndicator.NewActivityStat);
        StatsManager.boolean_stats  = new Dictionary<string, bool>(_departureSnapshot.booleanStats);
        StatsManager.numbered_stats = new Dictionary<string, float>(_departureSnapshot.numberedStats);
        StatsManager.string_stats   = new Dictionary<string, string>(_departureSnapshot.stringStats);
        StatsManager.items          = new List<string>(_departureItems);
        if (activitySeen) StatsManager.Set_Boolean_Stat(PhoneIndicator.NewActivityStat, false);
        for (int i = 0; i < _departurePrefKeys.Length; i++)
        {
            if (!restoreCharacterPins && _departurePrefKeys[i] == "characterLocations") continue;
            if (_departurePrefs[i] == "") PlayerPrefs.DeleteKey(_departurePrefKeys[i]);
            else PlayerPrefs.SetString(_departurePrefKeys[i], _departurePrefs[i]);
        }
        PlayerPrefs.Save();
        WriteCheckpoint();
        return true;
    }

    private void EnsureStatsPopulated()
    {
        // Only fall back to the checkpoint if VNEngine actually wiped StatsManager —
        // otherwise this would clobber valid in-session stats (e.g. DayOffset) that were
        // just set by scene-graph nodes moments before this Home scene loaded.
        if (!StatsManager.Numbered_Stat_Exists("Week"))
            ReadCheckpoint();
        if (StatsManager.Numbered_Stat_Exists("Week")) return;

        // Fall back to the current slot's save file
        var slotSave = VNEngine.SaveManager.GetSaveForSlot(VNEngine.SaveManager.current_slot);
        if (slotSave != null)
        {
            if (slotSave.saved_numbered_stats != null)
                StatsManager.numbered_stats = new Dictionary<string, float>(slotSave.saved_numbered_stats);
            if (slotSave.saved_boolean_stats != null)
                StatsManager.boolean_stats  = new Dictionary<string, bool>(slotSave.saved_boolean_stats);
            if (slotSave.saved_string_stats != null)
                StatsManager.string_stats   = new Dictionary<string, string>(slotSave.saved_string_stats);
        }

        // Sanitize impossible Week-0 states (e.g. stale checkpoint written by old buggy code).
        // Only valid DayOffsets for orientation week: 4 = Friday Move-In Day, 5 = Saturday return.
        if (StatsManager.Get_Numbered_Stat("Week") == 0)
        {
            float savedOffset = StatsManager.Get_Numbered_Stat("DayOffset");
            if (savedOffset != 4f && savedOffset != 5f)
            {
                StatsManager.Set_Boolean_Stat(STAT_HOME_INITIALIZED, false);
                StatsManager.Set_Numbered_Stat("DayOffset", 4f);
                StatsManager.Set_Numbered_Stat("DayPhase",  0f);
                PlayerPrefs.DeleteKey(CP_PREFIX + "Week");
                PlayerPrefs.Save();
                Debug.Log($"[HomeCutsceneController] Corrupt Week-0 state (DayOffset={savedOffset}); reset to Move-In Day.");
            }
        }

        // Fresh new game — Week=0 and Move-In Day not yet run (HOME_INITIALIZED guards repeat init)
        if (StatsManager.Get_Numbered_Stat("Week") == 0 && !StatsManager.Get_Boolean_Stat(STAT_HOME_INITIALIZED))
        {
            StatsManager.Set_Numbered_Stat("Week",      0f); // week 0 = orientation
            StatsManager.Set_Numbered_Stat("DayOffset", 4f); // Aug 16 + 4 = Aug 20 (Friday, first orientation day)
            StatsManager.Set_Numbered_Stat("DayPhase",  0f);
            StatsManager.Set_Boolean_Stat(STAT_CLASS_ATTENDED, false);
            FootballScheduler.GenerateSchedule();
            GameEvents.EnsureSemesterRequiredEventsRegistered();
            Debug.Log("[HomeCutsceneController] No save found — initialized to Week 0 (orientation, Friday Aug 20).");
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Navigation out of Home
    // ══════════════════════════════════════════════════════════════════════════

    // description defaults to the destination's LocationData.displayName (falling back to
    // the raw scene name) — shown on the overlay so the player can confirm where they're headed.
    public static void NavigateOut(string targetScene, string description = null)
    {
        if (Instance != null)
            Instance.StartCoroutine(Instance.LeaveRoom(targetScene, description));
        else
            LocationRouter.Go(targetScene);
    }

    private static bool IsGameOpen() => FootballScheduler.IsGameOpen(
        Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("Week")),
        Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("DayPhase")));

    private void SetRinging(bool clock, bool mascot)
    {
        Ring(alarmClockAnimator, clock);
        Ring(mascotAnimator, mascot);

        // The mascot is hidden until it's earned
        static void Ring(Animator animator, bool on)
        {
            if (animator != null && animator.isActiveAndEnabled) animator.SetBool("Ringing", on);
        }
    }

    private void SilenceAlarm()
    {
        SetRinging(false, false);
        FMODAudioManager.Instance?.EndMusicOnce();
    }

    // Called by the Alarm Clock's button: class in the morning, the game on a game day afternoon.
    public void ShowAlarmModal()
    {
        if (IsGameOpen())
        {
            ShowGameDayModal();
            return;
        }
        if (alarmModal == null || IsCutscenePlaying) return;
        SilenceAlarm();
        StartCoroutine(RunAlarmModalPrompt());
    }

    // Called by the Mascot's button, and by the Alarm Clock's when the game is open.
    public void ShowGameDayModal()
    {
        if (gameDayModal == null || IsCutscenePlaying || !IsGameOpen()) return;
        SilenceAlarm();
        StartCoroutine(RunGameDayModalPrompt());
    }

    private IEnumerator RunGameDayModalPrompt()
    {
        IsCutscenePlaying = true;
        _morningChoice = MorningChoice.None;

        int week = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("Week"));
        var game = FootballScheduler.GetThisWeeksGame(week);
        if (game == null)
        {
            IsCutscenePlaying = false;
            yield break;
        }

        if (gameDayTitleText != null)
            gameDayTitleText.text = $"{game.opponent.mascot} vs. Sentinels";
        if (gameDayDescriptionText != null)
            gameDayDescriptionText.text = BuildGameDayDescription(game, week) +
                " You can also catch the shuttle to the game from your map.";

        goToCheerButton?.onClick.RemoveAllListeners();
        goToCheerButton?.onClick.AddListener(() => _morningChoice = MorningChoice.GoToCheer);
        dismissGameDayButton?.onClick.RemoveAllListeners();
        dismissGameDayButton?.onClick.AddListener(() => _morningChoice = MorningChoice.DismissGameDay);

        gameDayModal.gameObject.SetActive(true);
        yield return new WaitUntil(() => _morningChoice != MorningChoice.None);

        gameDayModal.gameObject.SetActive(false);
        IsCutscenePlaying = false;

        if (_morningChoice == MorningChoice.GoToCheer)
            yield return StartCoroutine(LeaveRoom(cheerScene));
    }

    // The game day modal's text: framing by where the game falls in the season, then momentum from
    // the last game, then the opponent's record, then who's coming. All the strings live here.
    private static string BuildGameDayDescription(FootballGame game, int week)
    {
        var opp = game.opponent;
        var games = FootballScheduler.GetAllGames();
        games.Sort((a, b) => a.week.CompareTo(b.week));
        int index = games.FindIndex(g => g.week == game.week);
        bool opener = index <= 0;
        bool finale = opp.isRival || index == games.Count - 1;
        var (ourWins, ourLosses) = FootballScheduler.GetSeasonRecord(week);
        var lines = new List<string>();

        // A. Framing
        if (opener)
        {
            lines.Add($"It's the season opener against the {opp.schoolName} {opp.mascot}. Ready to go?");
        }
        else if (finale)
        {
            lines.Add(opp.isRival
                ? $"It's the last game of the season, and it's against our rivals, the {opp.schoolName} {opp.mascot}."
                : $"It's the last game of the season, against the {opp.schoolName} {opp.mascot}.");
            if (ourLosses == 0 && ourWins > 0) lines.Add("A perfect season is on the line.");
            else if (ourWins == 0) lines.Add("One win here would make up for the whole season.");
            else lines.Add("Beat them and the season ends on a high.");
            if (opp.losses == 0 && opp.wins > 0)
                lines.Add($"The {opp.mascot} haven't lost all season. We have to change that!");
        }
        else if (index == games.Count - 2)
        {
            lines.Add($"The {opp.schoolName} {opp.mascot} are in town, and there's only one more game after this one.");
        }

        // B. Momentum
        var last = PreviousGame(games, game.week);
        if (!opener && last != null)
        {
            int streak = Streak(games, game.week, last.won);
            int margin = Mathf.Abs(last.homeScore - last.awayScore);
            if (last.won)
            {
                if (streak >= 2) lines.Add($"The Sentinels have won {streak} straight.");
                else if (margin >= 14) lines.Add($"After that {last.homeScore}-{last.awayScore} blowout, the stands should be packed.");
                else lines.Add($"Coming off a win, the Sentinels are {ourWins}-{ourLosses}.");
            }
            else
            {
                if (streak >= 2) lines.Add($"{streak} losses in a row. Something has to change.");
                else if (margin <= 7) lines.Add($"We lost the last one by {margin}. Today we get it back.");
                else lines.Add($"The Sentinels are {ourWins}-{ourLosses} and need a win.");
            }
        }

        // C. Opponent
        if (!opener && !finale)
        {
            if (opp.wins + opp.losses == 0) lines.Add($"Nobody knows much about the {opp.mascot} yet.");
            else if (opp.losses == 0) lines.Add($"The {opp.mascot} haven't lost yet ({opp.wins}-0).");
            else if (opp.wins == 0) lines.Add($"The {opp.mascot} haven't won a game yet (0-{opp.losses}).");
            else if (opp.wins > opp.losses) lines.Add($"The {opp.mascot} come in {opp.wins}-{opp.losses}.");
            else lines.Add($"The {opp.mascot} are {opp.wins}-{opp.losses}. This one's winnable.");
        }

        // D. Invitees
        var invitees = FootballScheduler.GetAcceptedInvitees();
        if (invitees.Count > 0)
        {
            var names = invitees.ConvertAll(Name);
            string who = names.Count == 1 ? names[0]
                : string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[names.Count - 1];
            lines.Add($"{who} {(names.Count == 1 ? "is" : "are")} meeting you there.");
        }

        return string.Join(" ", lines);

        static FootballGame PreviousGame(List<FootballGame> all, int beforeWeek)
        {
            FootballGame prev = null;
            foreach (var g in all)
                if (g.week < beforeWeek && g.played) prev = g;
            return prev;
        }

        // Consecutive played games before this one with the same result, most recent first.
        static int Streak(List<FootballGame> all, int beforeWeek, bool won)
        {
            int count = 0;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var g = all[i];
                if (g.week >= beforeWeek || !g.played) continue;
                if (g.won != won) break;
                count++;
            }
            return count;
        }

        static string Name(Character c)
        {
            string s = c.ToString().ToLower();
            return char.ToUpper(s[0]) + s.Substring(1);
        }
    }

    private IEnumerator RunAlarmModalPrompt()
    {
        IsCutscenePlaying = true;
        _morningChoice = MorningChoice.None;

        // Class prompt — notYetButton lives inside alarmModal and shows with it.
        // goToClassButton is the alarm clock itself; player taps it to confirm going to class.
        goToClassButton?.onClick.RemoveAllListeners();
        goToClassButton?.onClick.AddListener(() => _morningChoice = MorningChoice.GoToClass);
        notYetButton?.onClick.RemoveAllListeners();
        notYetButton?.onClick.AddListener(() => _morningChoice = MorningChoice.SkipForNow);

        alarmModal.gameObject.SetActive(true);
        yield return new WaitUntil(() => _morningChoice != MorningChoice.None);

        alarmModal.gameObject.SetActive(false);
        // Remove the GoToClass listener so a future tap on the alarm clock opens a fresh modal
        // rather than immediately navigating.
        goToClassButton?.onClick.RemoveAllListeners();

        if (_morningChoice == MorningChoice.GoToClass)
            yield return StartCoroutine(LeaveRoom(classScene));

        IsCutscenePlaying = false;
    }

    // The date shown on the way out. Week and DayOffset can already point at the return home (or
    // be moved on mid-conversation), so texts sent during the visit are dated from this instead.
    private static void RecordVisitDate(int week, int dayOffset)
    {
        StatsManager.Set_Numbered_Stat("VisitWeek", week);
        StatsManager.Set_Numbered_Stat("VisitDayOffset", dayOffset);
    }

    private IEnumerator LeaveRoom(string targetScene, string description = null)
    {
        IsCutscenePlaying = true;
        FMODAudioManager.Instance?.FadeOutMusic(1f);

        // Before any flag mutation below, so quit-to-Home can undo them and any partial conversation.
        TakeDepartureSnapshot();

        int  leavingWeek  = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("Week"));
        int  leavingPhase = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("DayPhase"));

        if (targetScene == classScene)
        {
            // Morning class: mark attended. The Lecture Hall VN's NodeCheckpoint (set to
            // SecondHalfOfWeek) advances DayPhase→1 when the conversation ends.
            StatsManager.Set_Boolean_Stat(STAT_CLASS_ATTENDED, true);
        }
        else
        {
            // Any non-class destination: the day is consumed.
            // Mark skip penalty if player is still in the morning phase.
            // NOTE: never reset back to false anywhere, so it doubles as a semester-wide
            // "never skipped a class" signal for GradeCalculator's perfect_attendance achievement.
            // Don't add a per-week reset without updating that check.
            if (leavingPhase == 0 && leavingWeek >= 1 &&
                targetScene != cheerScene && targetScene != footballScene)
            {
                StatsManager.Set_Boolean_Stat(STAT_SKIPPED_CLASS, true);
            }
        }

        WriteCheckpoint();

        int  dayOffset      = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("DayOffset"));
        bool isGameDeparture = targetScene == cheerScene || targetScene == footballScene;
        int  displayOffset  = isGameDeparture ? 5 : dayOffset;   // Saturday = Monday + 5 days
        int  displayPhase   = isGameDeparture ? 1 : leavingPhase; // game is always afternoon
        RecordVisitDate(leavingWeek, displayOffset);
        string dayAndTime   = SemesterHelper.GetDayAndTimeLabel(leavingWeek, displayOffset, displayPhase);
        string fullDate     = SemesterHelper.GetDateLabel(leavingWeek, displayOffset);
        var    locData      = LocationData.Find(targetScene);
        if (string.IsNullOrEmpty(description))
            description = locData?.displayName ?? LocationData.GetDisplayName(targetScene);
        overlay.SetContent(dayAndTime, description, null, fullDate, locData?.buildingName);

        yield return StartCoroutine(overlay.FadeIn());
        LocationRouter.Go(targetScene);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Scene load orchestration
    // ══════════════════════════════════════════════════════════════════════════

    private IEnumerator OrchestrateSceneLoad()
    {
        int  week      = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("Week"));
        int  dayOffset = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("DayOffset"));
        int  dayPhase  = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("DayPhase"));
        bool isFirstDay = week == 0 && !StatsManager.Get_Boolean_Stat(STAT_HOME_INITIALIZED);

        // Returning from a football/cheer game. If the Post Game VN's NodeCheckpoint ran,
        // DayPhase is already 0 (next morning). If it didn't run, DayPhase is still 1
        // (game-day afternoon) — advance the week manually as a fallback.
        bool justReturnedFromGame = StatsManager.Get_Boolean_Stat("JustReturnedFromGame");
        if (justReturnedFromGame)
        {
            StatsManager.Set_Boolean_Stat("JustReturnedFromGame", false);
            if (dayPhase == 1)
            {
                int newWeek = week + 1;
                StatsManager.Set_Numbered_Stat("Week",      newWeek);
                StatsManager.Set_Numbered_Stat("DayPhase",  0f);
                StatsManager.Set_Numbered_Stat("DayOffset", 0f);
                StatsManager.Set_Boolean_Stat("ClassAttendedThisWeek", false);
                FootballScheduler.SimulateUnplayedPastGames(newWeek);
                WriteCheckpoint();
                week      = newWeek;
                dayOffset = 0;
                dayPhase  = 0;
            }
        }

        // Safety: DayPhase=1 should only occur when class was attended this week.
        // If something left DayPhase=1 without setting ClassAttended, reset to morning.
        if (dayPhase == 1 && week >= 1 && !StatsManager.Get_Boolean_Stat(STAT_CLASS_ATTENDED))
        {
            dayPhase = 0;
            StatsManager.Set_Numbered_Stat("DayPhase", 0f);
        }

        // New week morning: clear ClassAttended for the fresh week.
        if (dayPhase == 0)
            StatsManager.Set_Boolean_Stat(STAT_CLASS_ATTENDED, false);

        // Skipped class: clear the flag (NodeCheckpoint already advanced the week when the
        // location VN ended — no second increment needed here).
        if (dayPhase == 0 && week >= 1 && StatsManager.Get_Boolean_Stat(STAT_SKIPPED_CLASS))
        {
            StatsManager.Set_Boolean_Stat(STAT_SKIPPED_CLASS, false);
            StatsManager.Set_Numbered_Stat("DayOffset", 0f);
            dayOffset = 0;
            WriteCheckpoint();
        }

        var newObjects = FindNewlyRevealedObjects();
        PrepareObjectVisibility(isFirstDay, newObjects);
        if (goToClassButton != null) goToClassButton.interactable = false;

        // Returning from class on a game week: advance to Saturday so the arrival overlay
        // and home calendar both show game day immediately.
        if (FootballScheduler.IsGameOpen(week, dayPhase))
        {
            dayOffset = 5;
            StatsManager.Set_Numbered_Stat("DayOffset", 5f);
            WriteCheckpoint();
        }

        string dayAndTime = SemesterHelper.GetDayAndTimeLabel(week, dayOffset, dayPhase);
        string fullDate   = SemesterHelper.GetDateLabel(week, dayOffset);

        // Quit-to-Home from the orientation conversation restores Week 0 / morning / initialized:
        // the player is back on Move-In Day night with the orientation button, no unpacking replay.
        bool isOrientationReturn = week == 0 && dayPhase == 0 && !isFirstDay
                                   && StatsManager.Get_Boolean_Stat(STAT_HOME_INITIALIZED);

        if (isFirstDay || isOrientationReturn)
        {
            // ── Move-In Day ──────────────────────────────────────────────────
            Debug.Log("[MoveInDay] Showing North Hall overlay, holding...");
            overlay.SetContent(dayAndTime, "North Hall", null, fullDate, "Winchester Residential College");
            yield return new WaitForSeconds(holdDuration);
            Debug.Log("[MoveInDay] Hold finished, fading overlay out...");
            yield return StartCoroutine(overlay.FadeOut());
            Debug.Log("[MoveInDay] Overlay faded out.");

            if (isFirstDay)
            {
                if (arrivalSprite != null && backgroundImage != null)
                {
                    Debug.Log("[MoveInDay] Showing arrival sprite...");
                    var normalSprite = backgroundImage.sprite;
                    backgroundImage.sprite = arrivalSprite;
                    yield return new WaitForSeconds(0.4f);
                    backgroundImage.sprite = normalSprite;
                    Debug.Log("[MoveInDay] Arrival sprite shown.");
                }

                Debug.Log("[MoveInDay] Animating base objects...");
                yield return StartCoroutine(AnimateBaseObjects());
                Debug.Log("[MoveInDay] Base objects animated.");

                StatsManager.Set_Boolean_Stat(STAT_HOME_INITIALIZED, true);
            }

            IsCutscenePlaying = false;
            _orientationButtonPressed = false;

            if (orientationButton != null)
            {
                Debug.Log("[MoveInDay] Activating orientation button.");
                orientationButton.onClick.RemoveAllListeners();
                orientationButton.onClick.AddListener(() => { _orientationButtonPressed = true; });
                orientationButton.gameObject.SetActive(true);
                yield return new WaitUntil(() => _orientationButtonPressed);
                Debug.Log("[MoveInDay] Orientation button pressed.");
                orientationButton.onClick.RemoveAllListeners();
                orientationButton.gameObject.SetActive(false);
            }

            IsCutscenePlaying = true;

            // Snapshot before the Saturday/afternoon writes so quit-to-Home from orientation
            // can restore Move-In Day (Week 0, DayOffset 4, DayPhase 0, HomeInitialized).
            TakeDepartureSnapshot();

            // Orientation is a Friday afternoon departure. Save DayOffset+1 (→ Saturday) so the
            // player returns home on Saturday. The local dayOffset (4 = Friday) is used for the
            // overlay label so the departure still reads "Friday Afternoon."
            StatsManager.Set_Numbered_Stat("DayOffset", dayOffset + 1f);
            StatsManager.Set_Numbered_Stat("DayPhase",  1f);
            RecordVisitDate(week, dayOffset);
            calendar?.SyncTimeOfDay();

            WriteCheckpoint();

            var orientLocData = LocationData.Find(orientationScene);
            yield return new WaitForSeconds(nightViewDuration);
            overlay.SetContent(SemesterHelper.GetDayAndTimeLabel(week, dayOffset, 1), "New Student Orientation", null, fullDate, orientLocData?.buildingName);
            yield return StartCoroutine(overlay.FadeIn());
            LocationRouter.Go(orientationScene);
            yield break;
        }

        // ── Normal visit (arriving home) ─────────────────────────────────────
        string description = GetDescription(week, dayOffset, dayPhase);
        overlay.SetContent(dayAndTime, description, null, fullDate, homeLocationData?.buildingName);
        yield return new WaitForSeconds(holdDuration);

        // Start revealing new achievement objects concurrently with the overlay fade-out
        // so they are already visible when the room is uncovered — no separate reveal cutscene.
        foreach (var obj in newObjects)
        {
            StartCoroutine(obj.RevealAnimate());
            StatsManager.Set_Boolean_Stat(REVEAL_PREFIX + obj.gameObject.name, true);
        }
        yield return StartCoroutine(overlay.FadeOut());

        // If Calendar queued a required event (midterms/finals), ask the player to take it
        // or skip (and fail) it before returning control.
        if (_pendingExam.HasValue)
        {
            var exam = _pendingExam.Value;
            _pendingExam = null;
            CommitFlags(week, dayOffset, dayPhase);
            yield return StartCoroutine(RunExamModalPrompt(exam));
            yield break;
        }

        CommitFlags(week, dayOffset, dayPhase);

        FinishCutscene();
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Exam prompt (reuses the Game Day modal)
    // ══════════════════════════════════════════════════════════════════════════

    private IEnumerator RunExamModalPrompt(EventInfo exam)
    {
        IsCutscenePlaying = true;
        bool isFinal = exam.type == EventType.Finals || exam.id == GameEvents.FinalsEventId;
        string dest  = string.IsNullOrEmpty(exam.location) ? classScene : exam.location;

        // No modal wired: fall back to the old forced redirect so the exam can't be skipped by accident.
        if (gameDayModal == null)
        {
            yield return StartCoroutine(LeaveRoom(dest));
            yield break;
        }

        var takeLabel = goToCheerButton      != null ? goToCheerButton.GetComponentInChildren<TMPro.TMP_Text>(true)      : null;
        var skipLabel = dismissGameDayButton != null ? dismissGameDayButton.GetComponentInChildren<TMPro.TMP_Text>(true) : null;
        string origTitle = gameDayTitleText?.text;
        string origDesc  = gameDayDescriptionText?.text;
        string origTake  = takeLabel?.text;
        string origSkip  = skipLabel?.text;

        string examName = isFinal ? "final" : "midterm";
        if (gameDayTitleText != null)
            gameDayTitleText.text = isFinal ? "Final Exam" : "Midterm Exam";
        if (gameDayDescriptionText != null)
            gameDayDescriptionText.text =
                $"Your {examName} exam is this morning in the {LocationData.GetDisplayName(dest)}. " +
                $"Go to class and take the exam, or skip it and fail the {examName}." +
                (isFinal ? " Either way, the semester ends today." : "");
        if (takeLabel != null) takeLabel.text = "Go to Class";
        if (skipLabel != null) skipLabel.text = "Skip Exam";

        _morningChoice = MorningChoice.None;
        goToCheerButton?.onClick.RemoveAllListeners();
        goToCheerButton?.onClick.AddListener(() => _morningChoice = MorningChoice.TakeExam);
        dismissGameDayButton?.onClick.RemoveAllListeners();
        dismissGameDayButton?.onClick.AddListener(() => _morningChoice = MorningChoice.SkipExam);

        gameDayModal.gameObject.SetActive(true);
        yield return new WaitUntil(() => _morningChoice != MorningChoice.None);
        gameDayModal.gameObject.SetActive(false);

        // Restore the Game Day modal for its normal use.
        goToCheerButton?.onClick.RemoveAllListeners();
        dismissGameDayButton?.onClick.RemoveAllListeners();
        if (gameDayTitleText       != null) gameDayTitleText.text       = origTitle;
        if (gameDayDescriptionText != null) gameDayDescriptionText.text = origDesc;
        if (takeLabel != null) takeLabel.text = origTake;
        if (skipLabel != null) skipLabel.text = origSkip;

        if (_morningChoice == MorningChoice.TakeExam)
            yield return StartCoroutine(LeaveRoom(dest));
        else
            yield return StartCoroutine(SkipExam(exam, isFinal));
    }

    private IEnumerator SkipExam(EventInfo exam, bool isFinal)
    {
        GradeCalculator.RecordMissedExam(exam.id);
        GameEvents.MarkCustomEventCompleted(exam.id);
        StatsManager.Set_Boolean_Stat(STAT_SKIPPED_CLASS, true);

        int week      = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("Week"));
        int dayOffset = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("DayOffset"));

        if (isFinal)
        {
            // Skipping the final ends the semester: straight to the closing credits.
            WriteCheckpoint();
            FMODAudioManager.Instance?.FadeOutMusic(1f);
            overlay.SetContent(SemesterHelper.GetDayAndTimeLabel(week, dayOffset, 0), "Final Exam — Missed", null,
                               SemesterHelper.GetDateLabel(week, dayOffset), homeLocationData?.buildingName);
            yield return StartCoroutine(overlay.FadeIn());
            yield return new WaitForSeconds(holdDuration);
            LocationRouter.Go(ClosingCredits.SceneName);
            yield break;
        }

        // Skipped midterm: the morning is gone, move on to the afternoon.
        // ClassAttended must be set, or the DayPhase=1 safety reset in OrchestrateSceneLoad undoes this.
        StatsManager.Set_Boolean_Stat(STAT_CLASS_ATTENDED, true);
        StatsManager.Set_Numbered_Stat("DayPhase", 1f);
        if (FootballScheduler.IsGameOpen(week, 1))
        {
            dayOffset = 5;
            StatsManager.Set_Numbered_Stat("DayOffset", 5f);
        }
        WriteCheckpoint();

        overlay.SetContent(SemesterHelper.GetDayAndTimeLabel(week, dayOffset, 1), "", null,
                           SemesterHelper.GetDateLabel(week, dayOffset), homeLocationData?.buildingName);
        yield return StartCoroutine(overlay.FadeIn());
        calendar?.SyncTimeOfDay();
        calendar?.SyncDate();
        yield return new WaitForSeconds(holdDuration);
        yield return StartCoroutine(overlay.FadeOut());

        FinishCutscene();
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Helpers
    // ══════════════════════════════════════════════════════════════════════════

    private string GetDescription(int week, int dayOffset, int dayPhase)
    {
        if (week == HOMECOMING_WEEK && !StatsManager.Get_Boolean_Stat(STAT_HOMECOMING_SHOWN)
            && FootballScheduler.GetThisWeeksGame(week) != null)
            return "Homecoming";

        if (week == SemesterHelper.MidtermsWeek && dayPhase == 0 && !StatsManager.Get_Boolean_Stat(STAT_MIDTERMS_SHOWN))
            return "Midterms";

        if (week == SemesterHelper.FinalsWeek && dayPhase == 0 && !StatsManager.Get_Boolean_Stat(STAT_FINALS_SHOWN))
            return "Finals";

        if (week == 1 && dayOffset == 1 && dayPhase == 0 && !StatsManager.Get_Boolean_Stat(STAT_CLASSES_START_SHOWN))
            return "Sylly Week";

        return "";
    }

    private List<HomeObject> FindNewlyRevealedObjects()
    {
        var result = new List<HomeObject>();
        if (home?.homeObjects == null) return result;

        foreach (var obj in home.homeObjects)
        {
            if (obj == null) continue;
            bool earned;
            switch (obj.condition)
            {
                case HomeObject.Condition.Achievement:
                    earned = StatsManager.Get_Boolean_Stat("Achievement_" + obj.achievementKey);
                    break;
                case HomeObject.Condition.HasItem:
                    earned = StatsManager.Has_Item(obj.itemKey);
                    break;
                default:
                    continue;
            }
            bool wasShown = StatsManager.Get_Boolean_Stat(REVEAL_PREFIX + obj.gameObject.name);
            if (earned && !wasShown) result.Add(obj);
        }
        return result;
    }

    private void PrepareObjectVisibility(bool isFirstDay, List<HomeObject> newObjects)
    {
        if (home?.homeObjects == null) return;

        foreach (var obj in home.homeObjects)
        {
            if (obj == null) continue;
            bool isNew        = newObjects.Contains(obj);
            bool isFirstDayObj = obj.condition == HomeObject.Condition.Always ||
                                 obj.condition == HomeObject.Condition.DayTimeOnly ||
                                 obj.condition == HomeObject.Condition.ClassAttended;
            bool wasShown     = StatsManager.Get_Boolean_Stat(REVEAL_PREFIX + obj.gameObject.name);
            bool needsAnim    = isNew || (isFirstDay && animateAllObjectsOnFirstDay && isFirstDayObj && !wasShown);

            if (needsAnim)
                obj.gameObject.SetActive(false);
            else
                obj.Refresh();
        }
    }

    private IEnumerator AnimateBaseObjects()
    {
        if (home?.homeObjects == null)
        {
            Debug.Log("[MoveInDay][AnimateBaseObjects] home or home.homeObjects is null -- exiting immediately.");
            yield break;
        }

        if (homeObjectsGroup != null)
            homeObjectsGroup.alpha = 1f;

        // Snapshot to avoid any collection-modification issues during iteration.
        var toReveal = new List<HomeObject>();
        foreach (var obj in home.homeObjects)
        {
            if (obj == null) continue;
            bool isFirstDayObj = obj.condition == HomeObject.Condition.Always ||
                                 obj.condition == HomeObject.Condition.DayTimeOnly ||
                                 obj.condition == HomeObject.Condition.ClassAttended;
            if (!isFirstDayObj) continue;
            if (StatsManager.Get_Boolean_Stat(REVEAL_PREFIX + obj.gameObject.name))
                obj.Refresh();
            else
                toReveal.Add(obj);
        }

        Debug.Log($"[MoveInDay][AnimateBaseObjects] home.homeObjects.Count={home.homeObjects.Count}, toReveal.Count={toReveal.Count}, revealDuration={revealDuration}, pauseBetweenReveals={pauseBetweenReveals}");

        foreach (var obj in toReveal)
        {
            Debug.Log($"[MoveInDay][AnimateBaseObjects] Revealing '{obj.gameObject.name}'...");

            // Get (or add) a CanvasGroup local to this object's own GameObject.
            // obj.canvasGroup points to the shared parent group — using it would fade all objects at once.
            CanvasGroup cg = obj.gameObject.GetComponent<CanvasGroup>();
            if (cg == null)
                cg = obj.gameObject.AddComponent<CanvasGroup>();

            cg.alpha = 0f;
            obj.gameObject.SetActive(true);
            if (obj.interactionButton != null) obj.interactionButton.interactable = false;

            float t = 0f;
            while (t < revealDuration)
            {
                t += Time.deltaTime;
                cg.alpha = Mathf.Clamp01(t / revealDuration);
                yield return null;
            }
            cg.alpha = 1f;
            Debug.Log($"[MoveInDay][AnimateBaseObjects] Faded in '{obj.gameObject.name}'. Waiting {pauseBetweenReveals}s before next.");

            StatsManager.Set_Boolean_Stat(REVEAL_PREFIX + obj.gameObject.name, true);
            yield return new WaitForSeconds(pauseBetweenReveals);
            Debug.Log($"[MoveInDay][AnimateBaseObjects] Pause finished after '{obj.gameObject.name}'.");
        }
    }

    private void CommitFlags(int week, int dayOffset, int dayPhase)
    {
        if (week == HOMECOMING_WEEK && FootballScheduler.GetThisWeeksGame(week) != null)
            StatsManager.Set_Boolean_Stat(STAT_HOMECOMING_SHOWN, true);
        if (week == SemesterHelper.MidtermsWeek && dayPhase == 0)
            StatsManager.Set_Boolean_Stat(STAT_MIDTERMS_SHOWN, true);
        if (week == SemesterHelper.FinalsWeek && dayPhase == 0)
            StatsManager.Set_Boolean_Stat(STAT_FINALS_SHOWN, true);
        if (week == 1 && dayOffset == 1 && dayPhase == 0)
            StatsManager.Set_Boolean_Stat(STAT_CLASSES_START_SHOWN, true);
    }

    private void FinishCutscene()
    {
        IsCutscenePlaying = false;
        overlay?.HideImmediate();
        calendar?.SyncTimeOfDay();
        calendar?.SyncDate();
        home?.RefreshHomeObjects();

        int dayPhase = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("DayPhase"));
        int week     = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("Week"));

        // RefreshHomeObjects() may have deactivated the alarm clock via its DayTimeOnly condition.
        // Re-activate it so it stays visible.
        if (week >= 1 && alarmClockAnimator != null)
            alarmClockAnimator.gameObject.SetActive(true);

        bool classTime = week >= 1 && dayPhase == 0;
        bool gameOpen  = FootballScheduler.IsGameOpen(week, dayPhase);

        // goToClassButton is the alarm clock itself
        if (goToClassButton != null)
            goToClassButton.interactable = classTime || gameOpen;

        SetRinging(classTime || gameOpen, gameOpen);
        if (gameOpen)
            FMODAudioManager.Instance?.PlayMusicOnce(gameDayMusic);
    }

    // Called by the study mini-game (Solo mode) when it completes from within Home.unity.
    // Reads the current DayPhase to decide whether to advance to afternoon or next week.
    public void OnStudyComplete()
    {
        int phase = Mathf.FloorToInt(StatsManager.Get_Numbered_Stat("DayPhase"));
        if (phase == 0)
        {
            // Morning study → advance to afternoon
            StatsManager.Set_Boolean_Stat(STAT_CLASS_ATTENDED, true);
            StatsManager.Set_Numbered_Stat("DayPhase", 1f);
        }
        else
        {
            // Afternoon study → advance to next week's morning
            int week = Mathf.FloorToInt(StatsManager.Get_Numbered_Stat("Week"));
            int next = week + 1;
            StatsManager.Set_Numbered_Stat("Week",      next);
            StatsManager.Set_Numbered_Stat("DayPhase",  0f);
            StatsManager.Set_Numbered_Stat("DayOffset", 0f);
            StatsManager.Set_Boolean_Stat("ClassAttendedThisWeek", false);
            FootballScheduler.SimulateUnplayedPastGames(next);
        }
        WriteCheckpoint();
        LocationRouter.Go("Home");
    }
}
