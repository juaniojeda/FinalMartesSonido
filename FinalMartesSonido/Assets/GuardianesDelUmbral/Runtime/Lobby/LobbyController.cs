using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

[DisallowMultipleComponent]
public sealed class LobbyController : MonoBehaviour
{
    internal static bool ArrivingFromFinale;

    private enum Page { Home, Settings, Credits, Quit }

    private static readonly CultureInfo MenuCulture = CultureInfo.GetCultureInfo("es-AR");
    private const string UiSoundBank = "SB_UI";
    private const string ClickSound = "Play_Click_Button";
    private const string HoverSound = "Play_Hover_Button";

    [SerializeField] private UIDocument document;
    [SerializeField] private Camera lobbyCamera = null;
    [SerializeField] private Transform homeShot = null;
    [SerializeField] private Transform settingsShot = null;
    [SerializeField] private Transform creditsShot = null;
    [SerializeField] private AkGameObj ambienceEmitter;
    [SerializeField] private AkGameObj[] torchEmitters = System.Array.Empty<AkGameObj>();
    [SerializeField] private string gameplayScenePath = "Assets/GuardianesDelUmbral/Scenes/GuardianesDelUmbral.unity";

    private PanelSettings runtimePanel;
    private VisualElement root;
    private VisualElement[] views;
    private VisualElement curtain;
    private Label status;
    private Slider sensitivity;
    private Toggle invertY;
    private Page currentPage;
    private bool busy;
    private bool hasUiSoundBank;
    private readonly GuardianesDelUmbral.GuardianButtonWaves waves = new();
    private Button hovered;

    private void Start()
    {
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;

        if (lobbyCamera == null || homeShot == null || settingsShot == null || creditsShot == null)
        {
            Debug.LogError("Asigná la cámara y los tres planos del lobby en la escena.", this);
            return;
        }

        root = InitializeDocument();
        if (root == null)
            return;

        views = new[]
        {
            root.Q("home-view"), root.Q("settings-view"), root.Q("credits-view"), root.Q("quit-view")
        };
        curtain = root.Q("screen-fade");
        status = root.Q<Label>("status-label");
        var lobbySurface = root.Q(className: "lobby");
        lobbySurface.RegisterCallback<GeometryChangedEvent>(ev =>
            lobbySurface.EnableInClassList("lobby--compact", ev.newRect.width < 1050f || ev.newRect.height < 650f));

        if (AkSoundEngine.IsInitialized())
        {
            AkBankManager.LoadBank(UiSoundBank, false, false);
            hasUiSoundBank = true;
        }
        RegisterControls();
        SetStatus(string.Empty);
        SetShot(homeShot);
        SetAudioMode(inCredits: false);
        Show(Page.Home);
        curtain.pickingMode = PickingMode.Ignore;
        curtain.style.opacity = 1f;
        if (ArrivingFromFinale) curtain.style.backgroundColor = Color.white;
        ArrivingFromFinale = false;
        StartCoroutine(RevealLobby());
    }

    private VisualElement InitializeDocument()
    {
        if (document != null)
            return document.rootVisualElement;

        var layout = Resources.Load<VisualTreeAsset>("BosqueLobby/Lobby");
        var theme = Resources.Load<ThemeStyleSheet>("BosqueLobby/RuntimeTheme");
        if (layout == null || theme == null)
        {
            Debug.LogError("Faltan el diseño o el tema de UI Toolkit del lobby.", this);
            return null;
        }

        runtimePanel = ScriptableObject.CreateInstance<PanelSettings>();
        runtimePanel.name = "Panel del lobby";
        runtimePanel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        runtimePanel.referenceResolution = new Vector2Int(1600, 900);
        runtimePanel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        runtimePanel.match = 0.5f;
        runtimePanel.themeStyleSheet = theme;

        var panelObject = new GameObject("Menú del lobby");
        panelObject.SetActive(false);
        panelObject.transform.SetParent(transform, false);
        document = panelObject.AddComponent<UIDocument>();
        document.panelSettings = runtimePanel;
        document.visualTreeAsset = layout;
        panelObject.SetActive(true);
        return document.rootVisualElement;
    }

    private void RegisterControls()
    {
        root.Query<Button>().ForEach(button =>
        {
            button.clicked += () => PlayButtonSound(ClickSound);
            button.RegisterCallback<PointerEnterEvent>(_ => SetHover(button));
            button.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (hovered == button) SetHover(null);
            });
        });
        root.Q<Button>("play-button").clicked += Play;
        root.Q<Button>("settings-button").clicked += () => Navigate(Page.Settings);
        root.Q<Button>("credits-button").clicked += () => Navigate(Page.Credits);
        root.Q<Button>("quit-button").clicked += () => Navigate(Page.Quit);
        root.Q<Button>("settings-back-button").clicked += Back;
        root.Q<Button>("credits-back-button").clicked += Back;
        root.Q<Button>("quit-back-button").clicked += Back;
        root.Q<Button>("confirm-quit-button").clicked += Quit;
        root.Q<Button>("reset-settings-button").clicked += () =>
        {
            ForestLobbySettings.ResetDefaults();
            RefreshSettings();
        };

        sensitivity = root.Q<Slider>("sensitivity-slider");
        sensitivity.lowValue = ForestLobbySettings.MinMouseSensitivity;
        sensitivity.highValue = ForestLobbySettings.MaxMouseSensitivity;
        sensitivity.RegisterValueChangedCallback(change =>
        {
            ForestLobbySettings.MouseSensitivity = change.newValue;
            ShowSensitivity();
        });

        BindVolume("volume", value => ForestLobbySettings.MasterVolume = value);
        BindVolume("music", value => ForestLobbySettings.MusicVolume = value);
        BindVolume("sfx", value => ForestLobbySettings.SfxVolume = value);

        invertY = root.Q<Toggle>("invert-toggle");
        invertY?.RegisterValueChangedCallback(change => ForestLobbySettings.InvertMouseY = change.newValue);
        root.RegisterCallback<NavigationCancelEvent>(ev =>
        {
            Back();
            ev.StopPropagation();
        });
        RefreshSettings();
    }

    private void RefreshSettings()
    {
        sensitivity.SetValueWithoutNotify(ForestLobbySettings.MouseSensitivity);
        RefreshVolume("volume", ForestLobbySettings.MasterVolume);
        RefreshVolume("music", ForestLobbySettings.MusicVolume);
        RefreshVolume("sfx", ForestLobbySettings.SfxVolume);
        invertY?.SetValueWithoutNotify(ForestLobbySettings.InvertMouseY);
        ShowSensitivity();
    }

    private void ShowSensitivity()
    {
        var value = ForestLobbySettings.MouseSensitivity.ToString("0.00", MenuCulture);
        root.Q<Label>("sensitivity-value").text = $"{value}×";
    }

    private void BindVolume(string key, System.Action<float> setVolume)
    {
        var label = root.Q<Label>(key + "-value");
        root.Q<Slider>(key + "-slider").RegisterValueChangedCallback(change =>
        {
            setVolume(change.newValue);
            label.text = FormatVolume(change.newValue);
        });
    }

    private void RefreshVolume(string key, float value)
    {
        root.Q<Slider>(key + "-slider").SetValueWithoutNotify(value);
        root.Q<Label>(key + "-value").text = FormatVolume(value);
    }

    private static string FormatVolume(float value) => $"{Mathf.RoundToInt(value * 100f)} %";

    private void SetStatus(string message)
    {
        if (status == null)
            return;

        status.text = message;
        status.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private void Update()
    {
        if (hovered != null) waves.Tick(false);
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            Back();
    }

    private void SetHover(Button button)
    {
        if (hovered == button) return;
        if (hovered != null) hovered.style.backgroundImage = StyleKeyword.Null;
        waves.Stop();
        hovered = button;
        if (hovered == null) return;
        if (hovered.enabledInHierarchy) PlayButtonSound(HoverSound);
        waves.Tick(false);
        if (waves.Texture) hovered.style.backgroundImage = Background.FromRenderTexture(waves.Texture);
    }

    private void PlayButtonSound(string eventName)
    {
        if (!busy && isActiveAndEnabled && hasUiSoundBank && AkSoundEngine.IsInitialized())
            AkSoundEngine.PostEvent(eventName, lobbyCamera.gameObject);
    }

    private void Back() => Navigate(Page.Home);

    private void Navigate(Page page)
    {
        if (views == null || busy || currentPage == page)
            return;

        StartCoroutine(ChangePage(page));
    }

    private IEnumerator RevealLobby()
    {
        busy = true;
        yield return Fade(curtain, 1f, 0f, 0.65f);
        curtain.style.backgroundColor = StyleKeyword.Null;
        busy = false;
        Focus("play-button");
    }

    private IEnumerator ChangePage(Page next)
    {
        busy = true;
        SetStatus(string.Empty);
        var previous = currentPage;
        if (previous == Page.Settings)
            ForestLobbySettings.Save();

        yield return Fade(views[(int)previous], 1f, 0f, 0.16f);
        var target = ShotFor(next);
        if (previous == Page.Credits || next == Page.Credits)
        {
            // The crypt sits below the courtyard. A covered cut avoids moving through its ceiling.
            yield return Fade(curtain, 0f, 1f, 0.30f);
            SetAudioMode(next == Page.Credits);
            SetShot(target);
            lobbyCamera.transform.position -= target.forward * 0.25f;
            yield return MoveCamera(target, 0.8f, revealCamera: true);
        }
        else if (ShotFor(previous) != target)
        {
            yield return MoveCamera(target, 1.65f);
        }

        Show(next);
        yield return Fade(views[(int)next], 0f, 1f, 0.24f);
        busy = false;
        Focus(next == Page.Home ? HomeButtonFor(previous) : FirstControlFor(next));
    }

    private void SetAudioMode(bool inCredits)
    {
        if (!AkSoundEngine.IsInitialized())
            return;

        if (ambienceEmitter != null)
            AkSoundEngine.SetSwitch("Lobby", inCredits ? "Interior" : "Exterior", ambienceEmitter.gameObject);

        foreach (var torch in torchEmitters)
        {
            if (torch != null)
                AkSoundEngine.SetGameObjectOutputBusVolume(torch.gameObject, lobbyCamera.gameObject, inCredits ? 0f : 1f);
        }
    }

    private void Show(Page page)
    {
        SetHover(null);
        currentPage = page;
        for (int i = 0; i < views.Length; i++)
            views[i].style.display = i == (int)page ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void Focus(string name)
    {
        var control = root.Q(name);
        control.schedule.Execute(control.Focus);
    }

    private static string FirstControlFor(Page page) => page switch
    {
        Page.Settings => "volume-slider",
        Page.Credits => "credits-back-button",
        Page.Quit => "quit-back-button",
        _ => "play-button"
    };

    private static string HomeButtonFor(Page previous) => previous switch
    {
        Page.Settings => "settings-button",
        Page.Credits => "credits-button",
        Page.Quit => "quit-button",
        _ => "play-button"
    };

    private Transform ShotFor(Page page) => page switch
    {
        Page.Settings => settingsShot,
        Page.Credits => creditsShot,
        _ => homeShot
    };

    private void SetShot(Transform shot) => lobbyCamera.transform.SetPositionAndRotation(shot.position, shot.rotation);

    private IEnumerator MoveCamera(Transform target, float duration, bool revealCamera = false)
    {
        var cameraTransform = lobbyCamera.transform;
        cameraTransform.GetPositionAndRotation(out var startPosition, out var startRotation);
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, time / duration);
            cameraTransform.SetPositionAndRotation(
                Vector3.Lerp(startPosition, target.position, t),
                Quaternion.Slerp(startRotation, target.rotation, t));
            if (revealCamera)
                curtain.style.opacity = 1f - t;
            yield return null;
        }

        SetShot(target);
        if (revealCamera)
            curtain.style.opacity = 0f;
    }

    private static IEnumerator Fade(VisualElement element, float start, float end, float duration)
    {
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            element.style.opacity = Mathf.SmoothStep(start, end, time / duration);
            yield return null;
        }
        element.style.opacity = end;
    }

    private void Play()
    {
        if (busy)
            return;

        var buildIndex = SceneUtility.GetBuildIndexByScenePath(gameplayScenePath);
        if (buildIndex < 0)
        {
            SetStatus("La escena de juego no está habilitada en la lista de escenas del build.");
            return;
        }
        StartCoroutine(LoadGameplay(buildIndex));
    }

    private IEnumerator LoadGameplay(int buildIndex)
    {
        busy = true;
        ForestLobbySettings.Save();
        SetStatus("Entrando al bosque…");
        yield return Fade(views[(int)Page.Home], 1f, 0f, .24f);
        yield return Fade(curtain, 0f, 1f, .85f);
        GuardianesDelUmbral.GuardianLevel.ArrivingFromLobby = true;
        var operation = SceneManager.LoadSceneAsync(buildIndex);
        if (operation != null)
        {
            if (AkSoundEngine.IsInitialized() && ambienceEmitter != null &&
                ambienceEmitter.TryGetComponent<AkEvent>(out var ambienceEvent) &&
                ambienceEvent.playingId != AkSoundEngine.AK_INVALID_PLAYING_ID)
            {
                AkSoundEngine.StopPlayingID(ambienceEvent.playingId, 150);
            }

            yield return operation;
            yield break;
        }

        GuardianesDelUmbral.GuardianLevel.ArrivingFromLobby = false;
        views[(int)Page.Home].style.opacity = 1f;
        SetStatus("No se pudo abrir la escena de juego.");
        yield return Fade(curtain, 1f, 0f, 0.35f);
        busy = false;
        Focus("play-button");
    }

    private void Quit()
    {
        if (busy)
            return;

        StartCoroutine(ExitGame());
    }

    private IEnumerator ExitGame()
    {
        busy = true;
        ForestLobbySettings.Save();
        yield return Fade(curtain, 0f, 1f, 0.35f);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void OnApplicationQuit() => ForestLobbySettings.Save();

    private void OnDestroy()
    {
        SetHover(null);
        if (hasUiSoundBank) AkBankManager.UnloadBank(UiSoundBank);
        waves.Dispose();
        if (runtimePanel != null)
            Destroy(runtimePanel);
    }
}
