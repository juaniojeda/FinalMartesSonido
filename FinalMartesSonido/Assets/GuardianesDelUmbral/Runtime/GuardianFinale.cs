using System.Collections;
using UnityEngine;
using UnityEngine.Events;
#if UNITY_EDITOR
using UnityEngine.SceneManagement;
#endif

namespace GuardianesDelUmbral
{
    /// <summary>The additive scene borrows the original player, audio listener and Lumbre.</summary>
    public sealed class GuardianFinale : MonoBehaviour
    {
        [System.Serializable]
        public class Speaker
        {
            public string title;
            [TextArea(2, 4)] public string line;
            public Animator guardian;
            public Transform gaze;
            public Transform head;
            public Light lantern;
        }

        public Transform arrival;
        public Speaker[] speakers;
        public ParticleSystem sparks;
        public ParticleSystem seeds;
        public Light sunrise;
        [Header("Ritual del Último Amanecer")]
        [SerializeField, Range(.35f, 2.4f), Tooltip("Segundos que Lumbre necesita para encender cada estrella.")]
        float segundosPorEstrella = 1.2f;
        [SerializeField, Range(230, 700), Tooltip("Velocidad de Lumbre al trazar las constelaciones.")]
        float velocidadDeLumbre = 420;
        [SerializeField, Range(1, 24), InspectorName("Vueltas del círculo")]
        [Tooltip("Vueltas completas con el mouse alrededor de Lumbre para liberarla.")]
        int vueltasDelCirculo = 24;
        [SerializeField, Range(1f, 6f), InspectorName("Vueltas por segundo para tono máximo")]
        [Tooltip("Velocidad de giro que lleva Velocidad_Ruleta a 100. El tono lo define la curva de Wwise.")]
        float vueltasPorSegundoParaTonoMaximo = 3f;
        [Header("Despedida de Lumbre")]
        [SerializeField] GameObject gatoDeLumbre;
        [SerializeField, Range(1, 10), InspectorName("Maullidos por diálogo")]
        int maullidosPorDialogo = 5;
        [SerializeField, TextArea(2, 4)] string[] despedida;
        [Header("Marcas del Concilio · asignación opcional")]
        public UnityEvent onAren = new UnityEvent();
        public UnityEvent onNara = new UnityEvent();
        public UnityEvent onElian = new UnityEvent();
        [Tooltip("La última capa musical entra al completar la constelación de Elian, antes del círculo.")]
        public UnityEvent onWispReleased = new UnityEvent();
        public UnityEvent onDawn = new UnityEvent();

        const float ReadingTime = 2.4f;
        const string SoundBank = "SB_EscenaFinal";
        const string NightAmbienceEvent = "Play_Blend_Container_01";
        GameObject dialogueEmitter;
        uint dialoguePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        uint nightAmbiencePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        uint departurePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        GuardianAmbience worldAmbience;
        bool ownsSoundBank;
        int line = -1;
        float veil = 1, titleAlpha, progress, dawn;
        Transform traveler;
        DawnRitual ritual;
        LumbreSpirit spirit;
        LumbreVoice voice;
        CouncilNight night;

        internal bool IsReady => arrival && sparks && seeds && sunrise && speakers?.Length == 3
            && gatoDeLumbre && despedida?.Length == 3
            && System.Array.TrueForAll(speakers, s => s != null && s.guardian && s.gaze && s.lantern);

        void PlayDialogue(int index)
        {
            if (!isActiveAndEnabled || !AkSoundEngine.IsInitialized()) return;
            var speaker = speakers[index];
            if (!dialogueEmitter) dialogueEmitter = new GameObject("Voces del Concilio", typeof(AkGameObj));
            dialogueEmitter.transform.SetParent(speaker.gaze, false);
            AkSoundEngine.SetObjectPosition(dialogueEmitter, dialogueEmitter.transform);
            dialoguePlayingId = GuardianSounds.ForStage(index).PostAction(dialogueEmitter, "Saludo");
        }

        void StopDialogue()
        {
            if (dialoguePlayingId == AkSoundEngine.AK_INVALID_PLAYING_ID) return;
            if (AkSoundEngine.IsInitialized()) AkSoundEngine.StopPlayingID(dialoguePlayingId, 80);
            dialoguePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void CloseDialogue()
        {
            StopDialogue();
            if (dialogueEmitter) Destroy(dialogueEmitter);
            dialogueEmitter = null;
        }

        void StartSceneAudio(GuardianLevel level)
        {
            if (ownsSoundBank || !AkSoundEngine.IsInitialized()) return;
            AkBankManager.LoadBank(SoundBank, false, false);
            ownsSoundBank = true;
            nightAmbiencePlayingId = AkSoundEngine.PostEvent(NightAmbienceEvent, gameObject);

            // The forest scene stays loaded while the council is running.
            if (nightAmbiencePlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID && level.weather &&
                level.weather.TryGetComponent<GuardianAmbience>(out var ambience) && ambience.isActiveAndEnabled)
            {
                worldAmbience = ambience;
                worldAmbience.enabled = false;
            }
        }

        void SetDepartureAction(string action)
        {
            if (!isActiveAndEnabled || !ownsSoundBank || !AkSoundEngine.IsInitialized()) return;
            // The trail follows Lumbre and stays active after the cat and its heart disappear.
            var emitter = sparks.gameObject;
            if (!emitter.TryGetComponent<AkGameObj>(out _)) emitter.AddComponent<AkGameObj>();
            AkSoundEngine.SetObjectPosition(emitter, sparks.transform);
            if (AkSoundEngine.SetSwitch("Lumbre_Acciones", action, emitter) != AKRESULT.AK_Success)
            {
                StopDepartureSound();
                return;
            }

            // The continuous container changes from the run loop to the burst on the same playing ID.
            if (departurePlayingId == AkSoundEngine.AK_INVALID_PLAYING_ID)
                departurePlayingId = AkSoundEngine.PostEvent("Play_Correr_y_explosion", emitter);
        }

        internal void StopDepartureSound()
        {
            if (departurePlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(departurePlayingId, 35);
            departurePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void StopSceneAudio()
        {
            StopDepartureSound();
            if (nightAmbiencePlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(nightAmbiencePlayingId);
            nightAmbiencePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;

            if (ownsSoundBank) AkBankManager.UnloadBank(SoundBank);
            ownsSoundBank = false;
            if (worldAmbience) worldAmbience.enabled = true;
            worldAmbience = null;
        }

        void OnDisable()
        {
            CloseDialogue();
            voice?.Stop();
            voice = null;
            night?.Dispose();
            night = null;
            spirit?.Dispose();
            spirit = null;
            ritual?.Dispose();
            ritual = null;
            StopSceneAudio();
        }

        public void StopAlbaMusic()
        {
            var albaMusic = FindFirstObjectByType<GuardianAlbaMusic>();
            if (albaMusic) albaMusic.StopAtDawn();
        }

        void LateUpdate()
        {
            if (!traveler || Time.deltaTime <= 0) return;
            // The animation poses the neck each frame. Add a gentle inclination toward the traveler.
            foreach (var speaker in speakers)
            {
                var head = speaker.head;
                if (!head) continue;
                Vector3 delta = traveler.position - head.position;
                float tilt = Mathf.Clamp(-delta.normalized.y * 38, -12, 18);
                head.rotation = Quaternion.AngleAxis(tilt, speaker.guardian.transform.right) * head.rotation;
            }
        }

#if UNITY_EDITOR
        const string CatMenu = "Guardianes/Ensayar la despedida de Lumbre";

        [UnityEditor.MenuItem(CatMenu, true)]
        static bool CanRehearseCat() => Application.isPlaying
            ? FindFirstObjectByType<GuardianLevel>() && !FindFirstObjectByType<GuardianFinale>()
            : !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.sceneCount == 1
                && SceneManager.GetActiveScene().name == "ConcilioDelAlba";

        [UnityEditor.MenuItem(CatMenu)]
        static void RehearseCat()
        {
            // Starting in the lobby keeps the player's take in this Play session.
            if (Application.isPlaying)
            {
                var level = FindFirstObjectByType<GuardianLevel>();
                if (level) level.BeginRehearsal(true);
                return;
            }
            UnityEditor.SessionState.SetBool(CatMenu, true);
            UnityEditor.EditorApplication.EnterPlaymode();
        }

        // Direct Play in the isolated council uses the same player, music and transition as the portal.
        IEnumerator Start()
        {
            if (SceneManager.sceneCount != 1 || SceneManager.GetActiveScene() != gameObject.scene
                || FindFirstObjectByType<GuardianLevel>()) yield break;

            bool previewCat = UnityEditor.SessionState.GetBool(CatMenu, false);
            UnityEditor.SessionState.EraseBool(CatMenu);
            const string forest = "GuardianesDelUmbral";
            yield return SceneManager.LoadSceneAsync(forest, LoadSceneMode.Additive);
            var scene = SceneManager.GetSceneByName(forest);
            if (!scene.isLoaded) yield break;
            SceneManager.SetActiveScene(scene);
            yield return null; // Allow the forest's Start methods to run before the rehearsal cues.
            var level = FindFirstObjectByType<GuardianLevel>();
            if (level) level.BeginRehearsal(previewCat);
        }

        // When focus returns from the rehearsal menu, Game view can receive a key
        // through IMGUI alone. Accept it for one frame, ignoring keyboard repeats.
        KeyCode heldKey;
        int advanceFrame = -2;

        void OnGUI()
        {
            var e = Event.current;
            if (e.rawType == EventType.KeyUp && e.keyCode == heldKey) heldKey = KeyCode.None;
            if (line < 0 || Time.timeScale <= 0) return;
            bool pressed = e.rawType == EventType.KeyDown && e.keyCode != heldKey
                && e.keyCode == KeyCode.E;
            if (pressed) heldKey = e.keyCode;
            if (progress >= 1 && (pressed || (e.rawType == EventType.MouseDown && e.button == 0)))
                advanceFrame = Time.frameCount;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) heldKey = KeyCode.None;
        }
#endif

        bool Advance()
        {
            if (Time.deltaTime <= 0) return false;
#if UNITY_EDITOR
            if (Time.frameCount - advanceFrame <= 1) return true;
#endif
            return GuardianEncounter.AdvancePressed();
        }

        internal IEnumerator Perform(GuardianLevel level, bool previewCat)
        {
            StartSceneAudio(level);
            night = new CouncilNight(transform);
            night.DimForest(level.gameObject.scene);
            var player = level.player;
            var camera = player.viewCamera;
            traveler = camera.transform;
            var body = player.GetComponent<CharacterController>();
            bool wasEnabled = body.enabled;
            body.enabled = false;
            player.Teleport(arrival);
            Vector3 start = arrival.position;
            Vector3 wispHome = start + new Vector3(0, 3.1f, 5f);
            Vector3 center = start + new Vector3(0, 6.8f, 16);
            level.SummonGuide(wispHome);
            var wisp = level.wisp;
            float normalIntensity = level.wispLight ? level.wispLight.intensity : 0;
            float normalRange = level.wispLight ? level.wispLight.range : 0;
            float morningLight = sunrise.intensity;
            sunrise.intensity = 0;
            float[] lightLevels = new float[speakers.Length];
            for (int i = 0; i < speakers.Length; i++)
            {
                var speaker = speakers[i];
                lightLevels[i] = speaker.lantern.intensity;
                speaker.lantern.intensity *= .35f;
                speaker.guardian.Play("Idle", 0, .31f * i);
            }

            // Hold the entire triptych in frame even on narrower displays.
            float wide = Mathf.Max(52, Camera.HorizontalToVerticalFieldOfView(77, camera.aspect));
            if (previewCat)
            {
                veil = 0;
                player.LookAt(center);
                camera.fieldOfView = wide - 8;
                wisp.position = camera.transform.position + camera.transform.forward * 5.8f;
                for (int i = 0; i < speakers.Length; i++) speakers[i].lantern.intensity = lightLevels[i];
            }
            else
            {
                yield return PlayRitual(level, lightLevels, start, wispHome, center, wide);
            }

            foreach (var speaker in speakers) speaker.guardian.CrossFadeInFixedTime("Bless", .65f);
            PrepareAscent();
            spirit = new LumbreSpirit(gatoDeLumbre, transform, wisp);
            Vector3 fromLight = wisp.position;
            Vector3 meeting = camera.transform.position + new Vector3(.018f, .10f, 3.07f);
            Vector3 look = meeting - Vector3.up * .20f;
            float portrait = Mathf.Max(39, Camera.HorizontalToVerticalFieldOfView(46, camera.aspect));
            float initialFov = camera.fieldOfView;
            const float size = .98f;

            bool transformed = false;
            for (float t = 0; t < 2.65f; t += Time.deltaTime)
            {
                float near = Mathf.SmoothStep(0, 1, t / 1.7f);
                float appear = Mathf.SmoothStep(0, 1, (t - .82f) / 1.57f);
                float flare = Mathf.Exp(-Mathf.Pow((t - 1.34f) / .275f, 2));
                veil = .24f * flare;
                player.LookAt(Vector3.Lerp(center, look, near));
                camera.fieldOfView = Mathf.Lerp(initialFov, portrait, near);
                Vector3 approach = Vector3.Lerp(fromLight, meeting, near)
                    + Vector3.up * (.26f * Mathf.Sin(near * Mathf.PI));
                if (!transformed && t >= 1.30f)
                {
                    transformed = true;
                    sparks.transform.position = meeting;
                    Glow(sparks, meeting, 1.35f, .48f);
                    Halo(meeting);
                }
                if (level.wispLight) level.wispLight.intensity = normalIntensity * (1 + 2 * flare);
                spirit.Pose(approach, size * (.58f + .42f * appear), appear);
                yield return null;
            }
            veil = 0;
            player.LookAt(look);
            camera.fieldOfView = portrait;
            float nextMote = 0;
            float conversation = 0;
            for (int i = 0; i < despedida.Length; i++)
            {
                while (player.SoundMenuOpen || Time.deltaTime <= 0) yield return null;
                line = speakers.Length + i;
                voice = LumbreRecording.Speak(wisp.gameObject, maullidosPorDialogo);
                progress = 0;
                bool paused = false;
                for (float t = 0; ; t += Time.deltaTime)
                {
                    conversation += Time.deltaTime;
                    if (conversation >= nextMote)
                    {
                        nextMote = conversation + .085f;
                        float a = conversation * 4.8f;
                        Vector3 edge = new Vector3(Mathf.Cos(a) * .66f, -.47f, .42f * Mathf.Sin(a));
                        sparks.Emit(new ParticleSystem.EmitParams {
                            position = meeting + edge, startSize = .024f + .01f * Mathf.Cos(a * 6),
                            velocity = new Vector3(-edge.z * .4f, .32f + .21f * Mathf.Cos(a * 2.7f), edge.x * .32f),
                            startLifetime = 1.55f
                        }, 1);
                    }
                    float spoken = voice?.Tick(Time.deltaTime) ?? 1f;
                    spirit.Pose(meeting, size, 1, i, t, mouth: voice?.Mouth ?? -1f);
                    progress = Mathf.Min(Mathf.Clamp01(t / ReadingTime), spoken);
                    if (progress >= 1 && !paused && !player.SoundMenuOpen && Advance()) break;
                    paused = player.SoundMenuOpen;
                    yield return null;
                }
                voice?.Stop();
                voice = null;
                line = -1;
            }

            // The cat takes the first leap. The traveler rises into its wake a moment later.
            Vector3 sky = start + new Vector3(0, 18, 21);
            bool lifted = false, scattered = false, departurePaused = false;
            float nextGlow = 1.6f;
            for (float t = 0; t < 9.6f; t += Time.deltaTime)
            {
                bool paused = player.SoundMenuOpen || Time.deltaTime <= 0f;
                if (paused != departurePaused && departurePlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID
                    && AkSoundEngine.IsInitialized())
                {
                    departurePaused = paused;
                    AkSoundEngine.ExecuteActionOnPlayingID(paused ? AkActionOnEventType.AkActionOnEventType_Pause
                        : AkActionOnEventType.AkActionOnEventType_Resume, departurePlayingId, 20);
                }
                if (paused) { yield return null; continue; }

                float lift = Mathf.SmoothStep(0, 1, (t - 1.55f) / 5.65f);
                float rise = Mathf.SmoothStep(0, 1, (t - 2.4f) / 4.8f);
                float drift = Mathf.SmoothStep(0, 1, (t - 3.25f) / 6.35f);
                float charge = Mathf.SmoothStep(0, 1, (t - 6.1f) / 1.1f);
                dawn = Mathf.SmoothStep(0, 1, (t - 7.2f) / 2.4f);
                float flare = Mathf.Exp(-Mathf.Pow((t - 2.4f) / .32f, 2));
                veil = .18f * flare + .12f * charge;
                camera.fieldOfView = Mathf.Lerp(portrait, wide, Mathf.SmoothStep(0, 1, t / 3.6f)) + flare * 4;
                player.transform.position = start + new Vector3(0, 13.8f * rise, 10.8f * drift);
                Vector3 path = Vector3.Lerp(meeting, sky, lift) + new Vector3(
                    3.5f * Mathf.Sin(lift * 2 * Mathf.PI), 2.3f * Mathf.Sin(lift * Mathf.PI), 0);
                Vector3 target = Vector3.Lerp(look, path, Mathf.SmoothStep(0, 1, t / 1.85f));
                player.LookAt(Vector3.Lerp(target, start + new Vector3(0, 11f, 33), dawn));
                if (!lifted && t >= 1.55f)
                {
                    lifted = true;
                    sparks.transform.position = path;
                    sparks.Play();
                    SetDepartureAction("Correr");
                }
                if (!scattered)
                {
                    float visible = 1 - Mathf.SmoothStep(0, 1, (t - 6.72f) / .48f);
                    spirit.Pose(path, size + lift * 1.32f, visible, departure: t, flight: lift, flare: charge);
                    sparks.transform.position = path - Vector3.up * .30f;
                    if (t >= nextGlow && t < 7.2f)
                    {
                        nextGlow = t + .04f;
                        Glow(sparks, sparks.transform.position, .18f + lift * .64f + charge * 2.8f, .24f);
                    }
                    if (t >= 7.2f)
                    {
                        scattered = true;
                        spirit.Dispose();
                        spirit = null;
                        ScatterLight(sky);
                        SetDepartureAction("Explotar");
                        onDawn.Invoke();
                        wisp.gameObject.SetActive(false);
                        foreach (var speaker in speakers) speaker.guardian.CrossFadeInFixedTime("Idle", .8f);
                    }
                }
                if (level.wispLight && !scattered)
                {
                    level.wispLight.range = normalRange + lift * 12;
                    level.wispLight.intensity = normalIntensity * (1 + 3 * flare) + morningLight * lift * (.06f + .12f * charge);
                }
                float flash = Mathf.Exp(-Mathf.Pow((t - 7.2f) / .35f, 2));
                sunrise.intensity = morningLight * lift * (1 + 2.5f * flash + dawn);
                yield return null;
            }
            StopDepartureSound();
            dawn = 1f;
            if (level.wispLight)
            {
                level.wispLight.intensity = normalIntensity;
                level.wispLight.range = normalRange;
            }
            traveler = null;
            body.enabled = wasEnabled;
        }

        IEnumerator PlayRitual(GuardianLevel level, float[] lightLevels, Vector3 start, Vector3 wispHome, Vector3 center, float wide)
        {
            var player = level.player;
            var camera = player.viewCamera;
            var wisp = level.wisp;
            for (float t = 0; t < 3.6f; t += Time.deltaTime)
            {
                float s = Mathf.SmoothStep(0, 1, t / 3.6f);
                veil = 1 - Mathf.SmoothStep(0, 1, t / 1.45f);
                titleAlpha = Mathf.SmoothStep(0, 1, (t - .6f) / .85f) * Mathf.SmoothStep(1, 0, (t - 2.55f) / .95f);
                player.transform.position = start + Vector3.back * (3f * (1 - s));
                camera.fieldOfView = wide + 7 * (1 - s);
                player.LookAt(center + Vector3.down * (1 - s) * 4f);
                wisp.position = wispHome + new Vector3(Mathf.Sin(s * Mathf.PI) * 1.75f, .16f * Mathf.Sin(t * 2), -2 * (1 - s));
                yield return null;
            }
            veil = titleAlpha = 0;
            Vector3 aim = center;
            bool restorePointer = player.PointerLocked;
            ritual = new DawnRitual(level, sparks, segundosPorEstrella, velocidadDeLumbre, vueltasDelCirculo,
                vueltasPorSegundoParaTonoMaximo);
            for (int i = 0; i < speakers.Length; i++)
            {
                while (player.SoundMenuOpen || Time.deltaTime <= 0) yield return null;
                line = i;
                progress = 0;
                var speaker = speakers[i];
                speaker.guardian.CrossFadeInFixedTime("Speak", .45f);
                PlayDialogue(i);
                (i == 0 ? onAren : i == 1 ? onNara : onElian).Invoke();
                Vector3 from = aim, fromWisp = wisp.position;
                float previousFov = camera.fieldOfView;
                Vector3 to = Vector3.Lerp(center, speaker.gaze.position, .69f) + Vector3.down * 1.2f;
                Vector3 nearSpeaker = Vector3.Lerp(wispHome, speaker.gaze.position, .48f)
                    + new Vector3(i == 0 ? .95f : -.95f, -1f, 0);
                bool paused = false;
                for (float t = 0; ; t += Time.deltaTime)
                {
                    float pan = Mathf.SmoothStep(0, 1, t / 1.5f);
                    aim = Vector3.Lerp(from, to, pan);
                    player.LookAt(aim);
                    camera.fieldOfView = Mathf.Lerp(previousFov, wide - 8, pan);
                    wisp.position = Vector3.Lerp(fromWisp, nearSpeaker, pan)
                        + Vector3.up * (.14f * Mathf.Sin(t * 2.3f) + .65f * Mathf.Sin(pan * Mathf.PI));
                    speaker.lantern.intensity = lightLevels[i] * Mathf.Lerp(.35f, 1, pan);
                    progress = Mathf.Clamp01(t / ReadingTime);
                    if (progress >= 1 && !paused && !player.SoundMenuOpen && Advance()) break;
                    paused = player.SoundMenuOpen;
                    yield return null;
                }
                StopDialogue();
                line = -1;
                speaker.guardian.CrossFadeInFixedTime("Bless", .5f);
                player.SetPointerLock(true);
                yield return ritual.Trace(i, speaker, lightLevels[i]);
                speaker.guardian.CrossFadeInFixedTime("Idle", .5f);
            }

            onWispReleased.Invoke();
            CloseDialogue();
            Vector3 lastGaze = aim;
            Vector3 lastStar = wisp.position;
            for (float t = 0; t < 1.2f; t += Time.deltaTime)
            {
                float turn = Mathf.SmoothStep(0, 1, t / 1.2f);
                aim = Vector3.Lerp(lastGaze, center, turn);
                player.LookAt(aim);
                wisp.position = Vector3.Lerp(lastStar, camera.transform.position + camera.transform.forward * 6, turn);
                yield return null;
            }
            aim = center;
            player.LookAt(aim);
            player.SetPointerLock(false);
            yield return ritual.Release();
            while (player.SoundMenuOpen || Time.deltaTime <= 0) yield return null;
            ritual.Dispose();
            ritual = null;
            player.SetPointerLock(restorePointer);
        }

        void Halo(Vector3 center)
        {
            for (int i = 0; i < 52; i++)
            {
                float a = i * (2 * Mathf.PI / 52);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = center + radial * .54f - Vector3.up * .48f,
                    velocity = radial * .18f + Vector3.up * (.25f + i % 8 * .12f),
                    startLifetime = 1.15f + .18f * (i % 5),
                    startSize = .025f + .009f * (i % 4)
                }, 1);
            }
        }

        void PrepareAscent()
        {
            var main = sparks.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.65f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.35f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(.035f, .12f);
            var emission = sparks.emission;
            emission.rateOverTime = 100f;
            Brighten(sparks, 3f);
            Brighten(seeds, 2.25f);
        }

        // Both systems share the amber halo material with Lumbre. Only brighten these two renderers.
        static void Brighten(ParticleSystem system, float gain)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            if (!renderer || !renderer.sharedMaterial || !renderer.sharedMaterial.HasProperty("_EmissiveColor")) return;
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            Color color = renderer.sharedMaterial.GetColor("_EmissiveColor");
            block.SetColor("_EmissiveColor", new Color(color.r * gain, color.g * gain, color.b * gain, color.a));
            renderer.SetPropertyBlock(block);
        }

        static void Glow(ParticleSystem system, Vector3 center, float size, float lifetime)
        {
            system.Emit(new ParticleSystem.EmitParams
            {
                position = center, velocity = Vector3.zero, startSize = size, startLifetime = lifetime
            }, 1);
        }

        void ScatterLight(Vector3 center)
        {
            // A fast, thin spray opens the silhouette before the slower seeds fill the frame.
            sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            sparks.transform.position = center;
            var rays = sparks.main;
            rays.startLifetime = new ParticleSystem.MinMaxCurve(.38f, .85f);
            rays.startSpeed = new ParticleSystem.MinMaxCurve(8, 21);
            var spray = sparks.emission;
            spray.rateOverTime = 0f;
            spray.SetBursts(new[] { new ParticleSystem.Burst(0, 185) });
            var streaks = sparks.GetComponent<ParticleSystemRenderer>();
            streaks.renderMode = ParticleSystemRenderMode.Stretch;
            streaks.lengthScale = 1.4f;
            streaks.velocityScale = .055f;
            sparks.Play();

            seeds.transform.position = center;
            var main = seeds.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1100;
            main.startSize = new ParticleSystem.MinMaxCurve(.11f, .32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 12f);
            var emission = seeds.emission;
            emission.SetBursts(new[] {
                new ParticleSystem.Burst(0, 620), new ParticleSystem.Burst(.24f, 220), new ParticleSystem.Burst(.55f, 96)
            });
            seeds.Play();
            Glow(seeds, center, 16f, .52f);
            Glow(seeds, center, 9f, .94f);
            Glow(seeds, center, 5f, 1.55f);
        }

        internal static void DrawLight(float width, float height, float intensity)
        {
            GuardianUiTheme.Fill(new Rect(0, 0, width, height), new Color(1f, .91f, .72f, intensity));
        }

        internal void Draw(GuardianUiTheme ui, float width, float height)
        {
            if (dawn > 0)
            {
                GuardianUiTheme.Fill(new Rect(0, 0, width, height),
                    Color.Lerp(new Color(1f, .91f, .72f, veil), Color.white, dawn));
                return;
            }
            if (veil > 0) DrawLight(width, height, veil);
            if (titleAlpha > 0)
            {
                GUI.color = new Color(1, 1, 1, titleAlpha);
                ui.Label(new Rect(0, height * .73f, width, 80), "Concilio del Alba", ui.CenterTitle);
                ui.Divider(new Rect(width / 2 - 205, height * .73f + 76, 410, 41));
            }
            if (line < 0)
            {
                ritual?.Draw(ui, width, height);
                return;
            }
            bool cat = line >= speakers.Length;
            string name = cat ? "LUMBRE" : speakers[line].title;
            string text = cat ? despedida[line - speakers.Length] : speakers[line].line;
            float bodyHeight = Mathf.Max(65, ui.TextHeight(text, ui.CenterBody, 860));
            var panel = new Rect(width / 2 - 480, height - bodyHeight - 178, 960, bodyHeight + 150);
            ui.Panel(panel, .95f);
            ui.Label(new Rect(panel.x + 40, panel.y + 27, 880, 36), name, ui.CenterEyebrow);
            ui.Label(new Rect(panel.x + 50, panel.y + 65, 860, bodyHeight), text, ui.CenterBody);
            ui.Bar(new Rect(panel.center.x - 175, panel.yMax - 72, 350, 2), progress, GuardianUiTheme.Gold);
            string action = cat ? (line == speakers.Length + despedida.Length - 1 ? "Volar juntos" : "Continuar")
                : "Trazar " + DawnRitual.Names[line];
            ui.Label(new Rect(panel.x, panel.yMax - 62, panel.width, 30),
                progress >= 1 ? "E / CLIC  ·  " + action : "Escuchando…", ui.CenterSmall);
        }
    }
}
