using UnityEngine;
using FMODUnity;

/// The player's volume settings. Everything that makes sound goes through here: FMOD through its
/// mixer buses, and the remaining Unity audio through the AudioListener and the properties below.
public static class GameAudioSettings
{
    public const string MasterKey  = "MasterVolume";
    public const string MusicKey   = "MusicVolume";
    public const string EffectsKey = "EffectsVolume"; // includes ambience

    public const string MasterBus  = "bus:/";
    public const string MusicBus   = "bus:/Music";
    public const string EffectsBus = "bus:/Effects";

    public static event System.Action Changed;

    private static bool _muted;

    public static float Master  { get => Get(MasterKey);  set => Set(MasterKey, value); }
    public static float Music   { get => Get(MusicKey);   set => Set(MusicKey, value); }
    public static float Effects { get => Get(EffectsKey); set => Set(EffectsKey, value); }

    public static bool Muted
    {
        get => _muted;
        set { _muted = value; Apply(); }
    }

    private static float Get(string key) => Mathf.Clamp01(PlayerPrefs.GetFloat(key, 1f));

    private static void Set(string key, float value)
    {
        PlayerPrefs.SetFloat(key, Mathf.Clamp01(value));
        Apply();
    }

    public static void Apply()
    {
        float master = _muted ? 0f : Master;
        AudioListener.volume = master;

        // Before the banks load there are no buses yet; FMODAudioManager applies again once they have
        if (RuntimeManager.HaveAllBanksLoaded)
        {
            SetBus(MasterBus, master);
            SetBus(MusicBus, Music);
            SetBus(EffectsBus, Effects);
        }

        Changed?.Invoke();
    }

    private static void SetBus(string path, float volume)
    {
        var result = RuntimeManager.StudioSystem.getBus(path, out var bus);
        if (result == FMOD.RESULT.OK)
            result = bus.setVolume(volume);
        if (result != FMOD.RESULT.OK)
            Debug.LogWarning($"[GameAudioSettings] Could not set volume of '{path}': {result}. Are the FMOD banks up to date?");
    }

    /// Clears PlayerPrefs for a new game without losing the player's volume settings.
    public static void DeleteAllPrefsExceptVolume()
    {
        float master = Master, music = Music, effects = Effects;
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetFloat(MasterKey, master);
        PlayerPrefs.SetFloat(MusicKey, music);
        PlayerPrefs.SetFloat(EffectsKey, effects);
        PlayerPrefs.Save();
    }
}
