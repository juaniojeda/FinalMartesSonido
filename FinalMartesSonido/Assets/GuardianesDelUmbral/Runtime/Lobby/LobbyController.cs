using System.Collections;
using System.Globalization;
using GuardianesDelUmbral;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

[DisallowMultipleComponent]
public sealed class LobbyController : MonoBehaviour
{
    internal static bool ArrivingFromFinale;

    private enum Page { Home, Settings, Credits, Quit, Voice }

    private static readonly CultureInfo MenuCulture = CultureInfo.GetCultureInfo("es-AR");
    internal const string UiSoundBank = "SB_UI";
    internal const string ClickSound = "Play_Click_Button";
    internal const string HoverSound = "Play_Hover_Button";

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
    private LumbreVoiceMenu voice;
    private Slider sensitivity;
    private Toggle invertY;
    private Page currentPage;
    private bool busy;
    private bool hasUiSoundBank;
    private readonly GuardianesDelUmbral.GuardianButtonWaves waves = new();
    private Button hovered;
    private uint lastHoverSound, lastClickSound;
    private VectorImage homeFill, homeSprig;

    private void Start()
    {
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;

        if (lobbyCamera == null || homeShot == null || settingsShot == null || creditsShot == null)
        {
            Debug.LogError("Asigná la cámara y los tres planos del lobby en la escena.", this);
            return;
        }

        LumbreRecording.Forget();
        root = InitializeDocument();
        if (root == null)
            return;

        views = new[]
        {
            root.Q("home-view"), root.Q("settings-view"), root.Q("credits-view"), root.Q("quit-view"), root.Q("voice-view")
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
        DecorateMenuButtons();
        RegisterControls();
        voice = new LumbreVoiceMenu(views[(int)Page.Voice], BeginGame);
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

    private void DecorateMenuButtons()
    {
        var art = Resources.LoadAll<Sprite>("GuardianUI/GuardianUiAtlas");
        var frame = System.Array.Find(art, sprite => sprite.name == "ButtonOutline");
        if (!frame) return;

        homeFill = CreateHomeFill();
        homeSprig = CreateHomeSprig();
        root.Query<Button>(className: "menu-button").ForEach(button =>
        {
            if (!views[(int)Page.Home].Contains(button) && !views[(int)Page.Voice].Contains(button)) return;
            button.AddToClassList("home-button");
            button.style.backgroundImage = Background.FromVectorImage(homeFill);
            AddOrnament(button, new Image { sprite = frame }, "home-frame");
            AddOrnament(button, new Image { vectorImage = homeSprig }, "home-sprig-left");
            AddOrnament(button, new Image { vectorImage = homeSprig }, "home-sprig-right");
        });
    }

    private static void AddOrnament(Button button, Image ornament, string styleClass)
    {
        ornament.scaleMode = ScaleMode.StretchToFill;
        ornament.pickingMode = PickingMode.Ignore;
        ornament.AddToClassList(styleClass);
        button.Add(ornament);
    }

    private static VectorImage CreateHomeFill()
    {
        // Match the two points and shoulders of ButtonOutline and the framed wave mask.
        var fill = ScriptableObject.CreateInstance<VectorImage>();
        using var painter = new Painter2D();
        painter.fillGradient = FillGradient.MakeLinearGradient(Color.white, new Color(.61f, .69f, .72f),
            Vector2.zero, new Vector2(0, 150), AddressMode.Clamp);
        painter.BeginPath();
        painter.MoveTo(new Vector2(0, 75));
        painter.LineTo(new Vector2(39, 36));
        painter.LineTo(new Vector2(39, 0));
        painter.LineTo(new Vector2(729, 0));
        painter.LineTo(new Vector2(729, 36));
        painter.LineTo(new Vector2(768, 75));
        painter.LineTo(new Vector2(729, 114));
        painter.LineTo(new Vector2(729, 150));
        painter.LineTo(new Vector2(39, 150));
        painter.LineTo(new Vector2(39, 114));
        painter.ClosePath();
        painter.Fill();
        painter.SaveToVectorImage(fill);
        return fill;
    }

    private static VectorImage CreateHomeSprig()
    {
        // A single small silhouette shared by all framed buttons, including the compact layout.
        var sprig = ScriptableObject.CreateInstance<VectorImage>();
        using var painter = new Painter2D();
        painter.strokeColor = new Color(.86f, .65f, .32f);
        painter.lineWidth = 1.1f;
        painter.BeginPath();
        painter.MoveTo(new Vector2(6, 35));
        painter.QuadraticCurveTo(new Vector2(12, 23), new Vector2(10, 8));
        painter.Stroke();

        void Leaf(float x, float y, float tipX, float tipY)
        {
            var stem = new Vector2(x, y);
            var tip = new Vector2(tipX, tipY);
            Vector2 middle = (stem + tip) * .5f;
            Vector2 normal = Vector2.Perpendicular(tip - stem).normalized;
            painter.fillColor = new Color(.97f, .81f, .49f);
            painter.BeginPath();
            painter.MoveTo(stem);
            painter.QuadraticCurveTo(middle + normal * 5.5f, tip);
            painter.QuadraticCurveTo(middle - normal * 3.3f, stem);
            painter.ClosePath();
            painter.Fill();
        }

        Leaf(9, 28, 0, 18);
        Leaf(9, 26, 20, 18);
        Leaf(10, 19, 2, 8);
        Leaf(10, 17, 19, 8);
        Leaf(10, 10, 11, 0);
        painter.SaveToVectorImage(sprig);
        return sprig;
    }

    private void RegisterControls()
    {
        root.Query<Button>().ForEach(button =>
        {
            // Use the press for audio tools so we can silence UI tails before capture or playback.
            if (button.name == "voice-record" || button.name == "voice-listen")
            {
                button.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 0 && button.enabledInHierarchy) PlayButtonSound(ClickSound);
                }, TrickleDown.TrickleDown);
                button.clicked += SilenceButtonSounds;
            }
            else button.clicked += () => PlayButtonSound(ClickSound);
            button.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (button.enabledInHierarchy) SetHover(button);
            });
            button.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (hovered == button) SetHover(null);
            });
        });
        root.Q<Button>("play-button").clicked += () => Navigate(Page.Voice);
        root.Q<Button>("voice-back").clicked += Back;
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
        if (currentPage == Page.Voice) voice.Tick();
        if (hovered != null && (!hovered.enabledInHierarchy || hovered.ClassListContains("recording")))
            SetHover(null);
        if (hovered != null) waves.Tick(hovered.ClassListContains("home-button"));
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            Back();
    }

    private void SetHover(Button button)
    {
        if (hovered == button) return;
        if (hovered != null)
        {
            if (hovered.ClassListContains("home-button"))
            {
                hovered.style.backgroundImage = Background.FromVectorImage(homeFill);
                hovered.style.unityBackgroundImageTintColor = StyleKeyword.Null;
            }
            else hovered.style.backgroundImage = StyleKeyword.Null;
        }
        waves.Stop();
        hovered = button;
        if (hovered == null) return;
        if (hovered.enabledInHierarchy) PlayButtonSound(HoverSound);
        bool framed = hovered.ClassListContains("home-button");
        waves.Tick(framed);
        if (!waves.Texture) return;
        if (framed) hovered.style.unityBackgroundImageTintColor = Color.white;
        hovered.style.backgroundImage = Background.FromRenderTexture(waves.Texture);
    }

    private void PlayButtonSound(string eventName)
    {
        if (busy || !isActiveAndEnabled || !hasUiSoundBank || voice?.AudioActive == true ||
            !AkSoundEngine.IsInitialized()) return;
        uint id = AkSoundEngine.PostEvent(eventName, lobbyCamera.gameObject);
        if (eventName == HoverSound) lastHoverSound = id;
        else lastClickSound = id;
    }

    private void SilenceButtonSounds()
    {
        if (!AkSoundEngine.IsInitialized()) return;
        if (lastHoverSound != AkSoundEngine.AK_INVALID_PLAYING_ID) AkSoundEngine.StopPlayingID(lastHoverSound, 8);
        if (lastClickSound != AkSoundEngine.AK_INVALID_PLAYING_ID) AkSoundEngine.StopPlayingID(lastClickSound, 8);
        lastHoverSound = lastClickSound = AkSoundEngine.AK_INVALID_PLAYING_ID;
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
        if (previous == Page.Voice) voice.Close();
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
        if (page == Page.Voice) voice.Open();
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
        Page.Voice => "voice-device",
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

    private void BeginGame(float[] samples)
    {
        if (busy || currentPage != Page.Voice)
            return;

        var buildIndex = SceneUtility.GetBuildIndexByScenePath(gameplayScenePath);
        if (buildIndex < 0)
        {
            SetStatus("La escena de juego no está habilitada en la lista de escenas del build.");
            return;
        }
        LumbreRecording.Keep(samples);
        voice.Close();
        StartCoroutine(LoadGameplay(buildIndex));
    }

    private IEnumerator LoadGameplay(int buildIndex)
    {
        busy = true;
        ForestLobbySettings.Save();
        SetStatus("Entrando al bosque…");
        yield return Fade(views[(int)Page.Voice], 1f, 0f, .24f);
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
        LumbreRecording.Forget();
        Show(Page.Home);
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

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) voice?.Interrupt();
    }

    private void OnDisable() => voice?.Interrupt();

    private void OnApplicationQuit() => ForestLobbySettings.Save();

    private void OnDestroy()
    {
        voice?.Dispose();
        SetHover(null);
        if (hasUiSoundBank) AkBankManager.UnloadBank(UiSoundBank);
        waves.Dispose();
        if (homeFill) Destroy(homeFill);
        if (homeSprig) Destroy(homeSprig);
        if (runtimePanel != null)
            Destroy(runtimePanel);
    }
}
