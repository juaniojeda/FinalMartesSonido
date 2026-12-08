using UnityEngine;

public static class ForestLobbySettings
{
    public const float MinMouseSensitivity = 0.25f;
    public const float MaxMouseSensitivity = 2.5f;

    private const float DefaultMouseSensitivity = 1f;
    private const float DefaultMasterVolume = 1f;
    private const float MinimumMasterVolumeDb = -96f;
    private const string MasterVolumeParameter = "Volumen_Master";
    private const string MouseSensitivityKey = "ForestLobby.MouseSensitivity";
    private const string MasterVolumeKey = "ForestLobby.MasterVolume";
    private const string InvertMouseYKey = "ForestLobby.InvertMouseY";

    private static float mouseSensitivity = DefaultMouseSensitivity;
    private static float masterVolume = DefaultMasterVolume;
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
            ApplyMasterVolume();
            PlayerPrefs.SetFloat(MasterVolumeKey, masterVolume);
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
        masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, DefaultMasterVolume));
        invertMouseY = PlayerPrefs.GetInt(InvertMouseYKey, 0) == 1;
        var wwise = AkSoundEngineInitialization.Instance;
        wwise.initializationDelegate -= ApplyMasterVolume;
        wwise.initializationDelegate += ApplyMasterVolume;
        ApplyMasterVolume();
    }

    private static void ApplyMasterVolume()
    {
        AudioListener.volume = masterVolume;

        if (!AkSoundEngine.IsInitialized())
            return;

        var decibels = masterVolume > 0f
            ? Mathf.Max(MinimumMasterVolumeDb, 20f * Mathf.Log10(masterVolume))
            : MinimumMasterVolumeDb;
        AkSoundEngine.SetRTPCValue(MasterVolumeParameter, decibels);
    }

    public static void Save() => PlayerPrefs.Save();

    public static void ResetDefaults()
    {
        MouseSensitivity = DefaultMouseSensitivity;
        MasterVolume = DefaultMasterVolume;
        InvertMouseY = false;
        Save();
    }
}
