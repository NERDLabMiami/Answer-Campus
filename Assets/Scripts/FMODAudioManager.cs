using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System;
using UnityEngine;
using FMODUnity;
using FMOD.Studio;
using STOP_MODE = FMOD.Studio.STOP_MODE;
using System.Collections.Concurrent;
public class FMODAudioManager : MonoBehaviour
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PARAMETER_CALLBACK
    {
        public FMOD.Studio.PARAMETER_ID parameter;
        public float value;
        public float finalvalue;
    }
    public static FMODAudioManager Instance { get; private set; }
    private AudioSource audioSource;
    [System.NonSerialized] public FMOD.Studio.EventInstance currentMusic;
    [System.NonSerialized] public FMOD.Studio.EventInstance currentAmbient;
    private Guid _currentMusicGuid;          // what should be playing
    private Guid _currentMusicInstanceGuid;  // what currentMusic is an instance of
    private Guid _currentAmbientGuid;

    private EventReference _currentMusicEvent;
    private EventReference _savedMusicEvent;
    private bool _hasSavedMusic;

    // A track that plays through once and then gives way to the music it replaced
    private bool _playingOnce;
    private EventReference _musicAfterOnce;
    private EventReference LastingMusic => _playingOnce ? _musicAfterOnce : _currentMusicEvent;

    // Conversation music temporarily takes the place of the location's music (soundtrack and drums)
    public enum MusicPhase { Opening, Conflict, Resolution } // order matches the FMOD "Phase" labels
    private const string DrumsParameter = "CharacterDrumSelection";
    private const string PhaseParameter = "Phase";
    private const float StartupFadeDuration = 1.5f;
    private EventReference _locationMusicEvent;
    private bool _inConversationMusic;
    private MusicPhase _phase;
    private int _drumSet;
    private bool _changingMusic; // waiting for the previous music to fade out

    private Coroutine currentMusicCoroutine;
    private List<EventInstance> allCreatedInstances = new();
    private readonly ConcurrentQueue<string> _paramLog = new ConcurrentQueue<string>();
    private readonly Dictionary<EventInstance, EVENT_CALLBACK> _markerCbs = new(new EventInstanceComparer());
    

    public void PrintActiveMusicInstances()
    {
        Debug.Log("----- Active FMOD Music Instances -----");
        foreach (var instance in allCreatedInstances)
        {
            if (instance.isValid())
            {
                instance.getDescription(out var desc);
                desc.getPath(out string path);
                instance.getPlaybackState(out var state);
                Debug.Log($"Playing: {path}, State: {state}");
            }
        }
    }
    private class EventInstanceComparer : IEqualityComparer<EventInstance>
    {
        public bool Equals(EventInstance a, EventInstance b) => a.handle == b.handle;
        public int GetHashCode(EventInstance e) => e.handle.GetHashCode();
    }
    public void PlayMusic(EventReference evt, float fadeDuration = 1f)
    {
        if (evt.IsNull) return;

        // The location's music waits its turn until the conversation music ends
        if (_inConversationMusic)
        {
            _locationMusicEvent = evt;
            return;
        }

        SwitchMusic(evt, fadeDuration);
    }

    private void SwitchMusic(EventReference evt, float fadeDuration)
    {
        // The second check covers a transition that is still fading out the previous music
        if (_currentMusicGuid == evt.Guid && (currentMusic.isValid() || _changingMusic))
            return;

        _playingOnce = false;
        _currentMusicGuid = evt.Guid;
        _currentMusicEvent = evt;

        if (currentMusicCoroutine != null)
            StopCoroutine(currentMusicCoroutine);

        _changingMusic = true;
        currentMusicCoroutine = StartCoroutine(TransitionToNewMusic(evt, fadeDuration));
    }

    /// Plays a track once in place of the current music, which returns when the track ends
    /// or EndMusicOnce is called.
    public void PlayMusicOnce(EventReference evt, float fadeDuration = 1f)
    {
        if (evt.IsNull || _inConversationMusic || _currentMusicGuid == evt.Guid) return;

        var resume = LastingMusic;
        SwitchMusic(evt, fadeDuration);
        _musicAfterOnce = resume;
        _playingOnce = true;
        StartCoroutine(ResumeMusicWhenDone(evt));
    }

    public void EndMusicOnce(float fadeDuration = 1f)
    {
        if (!_playingOnce) return;

        if (_musicAfterOnce.IsNull)
            FadeOutMusic(fadeDuration);
        else
            SwitchMusic(_musicAfterOnce, fadeDuration);
    }

    private IEnumerator ResumeMusicWhenDone(EventReference evt)
    {
        bool started = false;
        while (_playingOnce && _currentMusicGuid == evt.Guid)
        {
            if (!_changingMusic)
            {
                var state = PLAYBACK_STATE.STOPPED;
                bool valid = currentMusic.isValid() && currentMusic.getPlaybackState(out state) == FMOD.RESULT.OK;
                if (state != PLAYBACK_STATE.STOPPED) started = true;
                else if (started || !valid) EndMusicOnce(0f);
            }
            yield return null;
        }
    }

    /// Replaces the location's soundtrack and drums with a theme, or, if that theme is already
    /// playing, crossfades to another phase of it. Ambience is left alone.
    public void PlayConversationMusic(EventReference theme, MusicPhase phase, float fadeDuration = 1f)
    {
        if (theme.IsNull) return;

        if (!_inConversationMusic)
        {
            _locationMusicEvent = LastingMusic;
            _inConversationMusic = true;
        }

        _phase = phase;
        if (_currentMusicInstanceGuid == theme.Guid && currentMusic.isValid())
            currentMusic.setParameterByName(PhaseParameter, (int)phase);

        SwitchMusic(theme, fadeDuration);
    }

    /// Ends the conversation music and brings back the location's soundtrack and drums.
    public void StopConversationMusic(float fadeDuration = 1f)
    {
        if (!_inConversationMusic) return;
        _inConversationMusic = false;

        if (_locationMusicEvent.IsNull)
            FadeOutMusic(fadeDuration);
        else
            SwitchMusic(_locationMusicEvent, fadeDuration);
    }

    // Nothing is playing any more, so the next PlayMusic must start even if it is the same event
    private void ForgetMusic()
    {
        if (currentMusicCoroutine != null)
        {
            StopCoroutine(currentMusicCoroutine);
            currentMusicCoroutine = null;
        }
        currentMusic = default;
        _currentMusicGuid = Guid.Empty;
        _currentMusicInstanceGuid = Guid.Empty;
        _currentMusicEvent = default;
        _locationMusicEvent = default;
        _inConversationMusic = false;
        _changingMusic = false;
        _playingOnce = false;
        _drumSet = 0;
    }

    public void PushMusic(EventReference evt, float fadeDuration = 1f)
    {
        _savedMusicEvent = LastingMusic;
        _hasSavedMusic = true;
        PlayMusic(evt, fadeDuration);
    }

    public void PopMusic(float fadeDuration = 1f)
    {
        if (!_hasSavedMusic) return;
        _hasSavedMusic = false;

        if (_savedMusicEvent.IsNull)
            StopMusic();
        else
            PlayMusic(_savedMusicEvent, fadeDuration);
    }

    public void PlayAmbient(EventReference evt, float fadeDuration = 1f)
    {
        if (evt.IsNull) return;

        if (_currentAmbientGuid == evt.Guid && currentAmbient.isValid())
            return;

        _currentAmbientGuid = evt.Guid;

        if (currentAmbient.isValid())
            StartCoroutine(FadeOutAndStop(currentAmbient, fadeDuration));

        currentAmbient = RuntimeManager.CreateInstance(evt);
        allCreatedInstances.Add(currentAmbient);
        currentAmbient.start();
    }
    public EventInstance StartEventWithTimeline(EventReference evt, Action<string,int> onMarker = null, Action<TIMELINE_BEAT_PROPERTIES> onBeat = null, Action onStopped = null, string paramName = null, float? paramValue = null, Transform attachTo = null, bool ignoreSeekSpeed = true) {
        // Create instance
        var inst = FMODUnity.RuntimeManager.CreateInstance(evt);
        if (!inst.isValid())
        {
            Debug.LogError("[FMODAudioManager] StartEventWithTimeline: Failed to create instance.");
            return default;
        }
        inst.getDescription(out var desc);
        desc.getPath(out string path);
        Debug.Log($"[FMOD] CreateInstance OK → {path}  handle={inst.handle}");

// after setParameterByName(...)
        if (!string.IsNullOrEmpty(paramName) && paramValue.HasValue)
        {
            var r = inst.setParameterByName(paramName, paramValue.Value, ignoreSeekSpeed);
            Debug.Log($"[FMOD] setParameter '{paramName}'={paramValue.Value} → {r}");
        }

        // Optional 3D attach (Rigidbody can be null)
        if (attachTo != null)
        {
            var rb = attachTo.GetComponent<Rigidbody>();
            FMODUnity.RuntimeManager.AttachInstanceToGameObject(inst, attachTo.gameObject, rb);
        }

        // Set parameter before start (so 0s transition regions see correct value)
        if (!string.IsNullOrEmpty(paramName) && paramValue.HasValue)
            inst.setParameterByName(paramName, paramValue.Value, ignoreSeekSpeed);

        // Copy delegates to locals to avoid closure surprises
        var _onMarker  = onMarker;
        var _onBeat    = onBeat;
        var _onStopped = onStopped;
// Create the delegate and store it so GC can't collect it
        EVENT_CALLBACK cb = (type, _inst, paramPtr) =>
        {
            // Local copies to guard against races
            var cbMarker  = _onMarker;
            var cbBeat    = _onBeat;
            var cbStopped = _onStopped;

            try
            {
                if ((type & EVENT_CALLBACK_TYPE.TIMELINE_BEAT) != 0 && cbBeat != null && paramPtr != IntPtr.Zero)
                {
                    var b = Marshal.PtrToStructure<FMOD.Studio.TIMELINE_BEAT_PROPERTIES>(paramPtr);
                    cbBeat(b);
                }
                else if ((type & EVENT_CALLBACK_TYPE.TIMELINE_MARKER) != 0 && cbMarker != null && paramPtr != IntPtr.Zero)
                {
                    var p = Marshal.PtrToStructure<FMOD.Studio.TIMELINE_MARKER_PROPERTIES>(paramPtr);
                    string marker = (string)p.name ?? string.Empty; // StringWrapper -> string
                    cbMarker(marker, p.position);
                }
                else if ((type & EVENT_CALLBACK_TYPE.STOPPED) != 0)
                {
                    // Fire stop, then unpin the callback so it can be GC'd
                    cbStopped?.Invoke();
                    _markerCbs.Remove(inst);   // <-- drop strong ref
                }
                
            }
            catch { /* never throw on FMOD thread */ }

            return FMOD.RESULT.OK;
        };

// Pin the delegate for this instance
        _markerCbs[inst] = cb;
        var mask = EVENT_CALLBACK_TYPE.TIMELINE_MARKER | EVENT_CALLBACK_TYPE.TIMELINE_BEAT | EVENT_CALLBACK_TYPE.STOPPED;
        inst.setCallback(cb, mask);
        // Start + release (release is safe; instance lives until STOPPED)
        var startResult = inst.start();
        Debug.Log($"[FMOD] start() → {startResult}");
        if (startResult != FMOD.RESULT.OK)
            Debug.LogError($"[FMODAudioManager] inst.start() failed: {startResult}");

        inst.release();

        return inst;
    }

    public void StopCurrent(bool allowFadeOut = true) => StopMusic(allowFadeOut);

    // Fades use unscaled time so they still finish while the game is paused
    private IEnumerator TransitionToNewMusic(EventReference newEvent, float fadeDuration)
    {
        if (currentMusic.isValid())
        {
            var outgoing = currentMusic;
            outgoing.getVolume(out float startVolume);
            float timer = 0f;

            while (timer < fadeDuration)
            {
                timer += Time.unscaledDeltaTime;
                outgoing.setVolume(Mathf.Lerp(startVolume, 0, timer / fadeDuration));
                yield return null;
            }

            outgoing.stop(STOP_MODE.ALLOWFADEOUT);
            outgoing.release();
        }

        currentMusic = RuntimeManager.CreateInstance(newEvent);
        _currentMusicInstanceGuid = newEvent.Guid;
        allCreatedInstances.Add(currentMusic);

        // Set before starting so the right loop or drums play from the first beat. An event without
        // the parameter ignores it.
        if (_inConversationMusic)
            currentMusic.setParameterByName(PhaseParameter, (int)_phase);
        else
            currentMusic.setParameterByName(DrumsParameter, _drumSet);

        currentMusic.start();
        _changingMusic = false;
    }

    public void FadeOutMusic(float duration)
    {
        if (currentMusic.isValid())
            StartCoroutine(FadeOutAndStop(currentMusic, duration));
        ForgetMusic();
    }

    public void FadeOutAmbient(float duration)
    {
        if (currentAmbient.isValid())
            StartCoroutine(FadeOutAndStop(currentAmbient, duration));
        currentAmbient = default;
        _currentAmbientGuid = Guid.Empty;
    }
    private IEnumerator FadeOutAndStop(FMOD.Studio.EventInstance instance, float duration)
    {
        float timer = 0f;
        instance.getVolume(out float startVolume);

        while (timer < duration)
        {
            timer += Time.unscaledDeltaTime;
            float newVol = Mathf.Lerp(startVolume, 0, timer / duration);
            instance.setVolume(newVol);
            yield return null;
        }

        instance.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
        Debug.Log($"Releasing instance {instance}");
        instance.release();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("FMODAudioManager [Auto]");
        go.AddComponent<FMODAudioManager>();
        // Awake runs immediately, sets Instance and DontDestroyOnLoad
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this.gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(this.gameObject);

        // Silence the buses before any scene starts its music; Start fades them in
        GameAudioSettings.StartupFade = 0f;
        GameAudioSettings.Apply();
    }

    private IEnumerator Start()
    {
        yield return new WaitUntil(() => RuntimeManager.HaveAllBanksLoaded);
        GameAudioSettings.Apply();

        while (GameAudioSettings.StartupFade < 1f)
        {
            yield return null;
            // Capped so that a slow first frame can't skip the fade
            GameAudioSettings.StartupFade += Mathf.Min(Time.unscaledDeltaTime, .05f) / StartupFadeDuration;
        }
    }

    public void StopAllAudio(float fadeDuration = 1f)
    {
        FadeOutMusic(fadeDuration);
        FadeOutAmbient(fadeDuration);
    }

    // Remembered, so it also applies to music that is still waiting for the previous track to fade
    public void SetDrums(int drumSet)
    {
        _drumSet = drumSet;
        if (currentMusic.isValid() && !_inConversationMusic)
            currentMusic.setParameterByName(DrumsParameter, drumSet);
    }

    public void PlayOneShot(EventReference evt, string paramName = null, float paramValue = 0f)
    {
        if (evt.IsNull) { Debug.LogWarning("[FMOD] PlayOneShot NULL"); return; }

        var inst = RuntimeManager.CreateInstance(evt);
        AttachIf3D(inst, GetListenerTransform(), GetListenerRigidbody());

        if (!string.IsNullOrEmpty(paramName))
        {
            var r = inst.setParameterByName(paramName, paramValue, true);
            if (r != FMOD.RESULT.OK) Debug.LogWarning($"[FMOD] setParam '{paramName}'={paramValue} -> {r}");
        }

        var startRes = inst.start();
        if (startRes != FMOD.RESULT.OK) Debug.LogWarning($"[FMOD] start() -> {startRes}");
        inst.release();
    }
    public IEnumerator PlayOneShotAndWaitPrecise(EventReference evt, string paramName = null, float paramValue = 0f)
    {
        if (evt.IsNull) { Debug.LogWarning("[FMOD] WaitPrecise with NULL event"); yield break; }

        var inst = RuntimeManager.CreateInstance(evt);
        Debug.Log($"Creating Event Instance {inst}");
        AttachIf3D(inst, GetListenerTransform(), GetListenerRigidbody());

        if (!string.IsNullOrEmpty(paramName))
        {
            var r = inst.setParameterByName(paramName, paramValue, true);
            if (r != FMOD.RESULT.OK) Debug.LogWarning($"[FMOD] setParam '{paramName}'={paramValue} -> {r}");
        }

        var startRes = inst.start();
        if (startRes != FMOD.RESULT.OK) Debug.LogWarning($"[FMOD] start() -> {startRes}");

        var deadline = Time.realtimeSinceStartup + 15f; // safety
        PLAYBACK_STATE state;
        do
        {
            yield return null;
            if (Time.realtimeSinceStartup > deadline)
            {
                Debug.LogWarning("[FMOD] WaitPrecise timed out; stopping instance.");
                break;
            }
            inst.getPlaybackState(out state);
        }
        while (state != PLAYBACK_STATE.STOPPED);

        inst.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT); // harmless if already stopped
        inst.release();
    }

    private static void AttachIf3D(EventInstance inst, Transform t, Rigidbody rb = null)
    {
        if (!inst.isValid() || t == null) return;
        inst.getDescription(out var desc);
        if (desc.isValid())
        {
            desc.is3D(out bool is3D);
            if (is3D)
                FMODUnity.RuntimeManager.AttachInstanceToGameObject(inst, t.gameObject, rb);
        }
    }
    private static Transform GetListenerTransform()
    {
        var sl = UnityEngine.Object.FindAnyObjectByType<FMODUnity.StudioListener>();
        if (sl) return sl.transform;

        return Camera.main ? Camera.main.transform : null;
    }

    private static Rigidbody GetListenerRigidbody()
    {
        var t = GetListenerTransform();
        return t ? t.GetComponent<Rigidbody>() : null;
    }

    public void StopMusic(bool allowFadeOut = true)
    {
        if (currentMusic.isValid())
        {
            currentMusic.stop(allowFadeOut ? STOP_MODE.ALLOWFADEOUT : STOP_MODE.IMMEDIATE);
            currentMusic.release();
        }
        ForgetMusic();
    }
}
