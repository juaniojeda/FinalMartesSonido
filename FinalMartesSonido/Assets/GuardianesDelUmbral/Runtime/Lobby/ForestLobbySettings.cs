using UnityEngine;

public static class ForestLobbySettings
{
    public const float MinMouseSensitivity = 0.25f;
    public const float MaxMouseSensitivity = 2.5f;

    private const float DefaultMouseSensitivity = 1f;
    private const float DefaultVolume = 1f;
    private const float MinimumVolumeParameter = -96f;
    private const string MasterVolumeParameter = "Volumen_Master";
    private const string MusicVolumeParameter = "Volumen_Musica";
    private const string SfxVolumeParameter = "Volumen_SFX";
    private const string MouseSensitivityKey = "ForestLobby.MouseSensitivity";
    private const string MasterVolumeKey = "ForestLobby.MasterVolume";
    private const string MusicVolumeKey = "ForestLobby.MusicVolume";
    private const string SfxVolumeKey = "ForestLobby.SfxVolume";
    private const string InvertMouseYKey = "ForestLobby.InvertMouseY";

    private static float mouseSensitivity = DefaultMouseSensitivity;
    private static float masterVolume = DefaultVolume;
    private static float musicVolume = DefaultVolume;
    private static float sfxVolume = DefaultVolume;
    private static bool invertMouseY;

    public static float MouseSensitivity
    {
        get => mouseSensitivity;
        set
        {
            mouseSensitivity = Mathf.Clamp(value, MinMouseSensitivity, MaxMouseSensitivity);
            PlayerPrefs.SetFloat(MouseSensitivityKey, mouseSensitivity);
        }
    }

    public static float MasterVolume
    {
        get => masterVolume;
        set
        {
            masterVolume = Mathf.Clamp01(value);
            AudioListener.volume = masterVolume;
            ApplyBus(MasterVolumeParameter, masterVolume);
            PlayerPrefs.SetFloat(MasterVolumeKey, masterVolume);
        }
    }

    public static float MusicVolume
    {
        get => musicVolume;
        set
        {
            musicVolume = Mathf.Clamp01(value);
            ApplyBus(MusicVolumeParameter, musicVolume);
            PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
        }
    }

    public static float SfxVolume
    {
        get => sfxVolume;
        set
        {
            sfxVolume = Mathf.Clamp01(value);
            ApplyBus(SfxVolumeParameter, sfxVolume);
            PlayerPrefs.SetFloat(SfxVolumeKey, sfxVolume);
        }
    }

    public static bool InvertMouseY
    {
        get => invertMouseY;
        set
        {
            invertMouseY = value;
            PlayerPrefs.SetInt(InvertMouseYKey, value ? 1 : 0);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Load()
    {
        mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(MouseSensitivityKey, DefaultMouseSensitivity),
            MinMouseSensitivity, MaxMouseSensitivity);
        masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, DefaultVolume));
        musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, DefaultVolume));
        sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumeKey, DefaultVolume));
        invertMouseY = PlayerPrefs.GetInt(InvertMouseYKey, 0) == 1;
        var wwise = AkSoundEngineInitialization.Instance;
        wwise.initializationDelegate -= ApplyVolumes;
        wwise.initializationDelegate += ApplyVolumes;
        ApplyVolumes();
    }

    private static void ApplyVolumes()
    {
        AudioListener.volume = masterVolume;
        ApplyBus(MasterVolumeParameter, masterVolume, 0);
        ApplyBus(MusicVolumeParameter, musicVolume, 0);
        ApplyBus(SfxVolumeParameter, sfxVolume, 0);
    }

    private static void ApplyBus(string parameter, float volume, int fadeMilliseconds = 40)
    {
        if (!AkSoundEngine.IsInitialized()) return;
        // The authored Bus Volume curves interpolate in linear gain between the RTPC endpoints.
        // Map the slider to its position on the curve and let Wwise apply the bus gain.
        float parameterValue = Mathf.Lerp(MinimumVolumeParameter, 0f, volume);
        AkSoundEngine.SetRTPCValue(parameter, parameterValue, AkSoundEngine.AK_INVALID_GAME_OBJECT, fadeMilliseconds);
    }

    public static void Save() => PlayerPrefs.Save();

    public static void ResetDefaults()
    {
        MouseSensitivity = DefaultMouseSensitivity;
        MasterVolume = MusicVolume = SfxVolume = DefaultVolume;
        InvertMouseY = false;
        Save();
    }
}
