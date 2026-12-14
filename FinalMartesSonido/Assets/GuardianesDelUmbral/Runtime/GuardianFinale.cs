using System.Collections;
using UnityEngine;
using UnityEngine.Events;
#if UNITY_EDITOR
using UnityEngine.SceneManagement;
#endif
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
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
        [Header("Marcas del Concilio · asignación opcional")]
        public UnityEvent onAren = new UnityEvent();
        public UnityEvent onNara = new UnityEvent();
        public UnityEvent onElian = new UnityEvent();
        [Tooltip("La última capa musical entra al completar la constelación de Elian, antes del círculo.")]
        public UnityEvent onWispReleased = new UnityEvent();
        public UnityEvent onDawn = new UnityEvent();

        const float ReadingTime = 2.4f;
        const string DialogueEvent = "Play_Sequence_Container_Charla";
        GameObject dialogueEmitter;
        uint dialoguePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        int line = -1;
        float veil = 1, titleAlpha, progress, dawn;
        Transform traveler;
        DawnRitual ritual;

        internal bool IsReady => arrival && sparks && seeds && sunrise && speakers?.Length == 3
            && System.Array.TrueForAll(speakers, s => s != null && s.guardian && s.gaze && s.lantern);

        void PlayDialogue(Speaker speaker)
        {
            if (!isActiveAndEnabled || !AkSoundEngine.IsInitialized()) return;
            // SB_IA advances Saludo, Advertencia and Consuelo per emitter. Move the same
            // one between the three speakers so the sequence doesn't restart each time.
            if (!dialogueEmitter) dialogueEmitter = new GameObject("Voces del Concilio", typeof(AkGameObj));
            dialogueEmitter.transform.SetParent(speaker.gaze, false);
            AkSoundEngine.SetObjectPosition(dialogueEmitter, dialogueEmitter.transform);
            dialoguePlayingId = AkSoundEngine.PostEvent(DialogueEvent, dialogueEmitter);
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

        void OnDisable()
        {
            CloseDialogue();
            ritual?.Dispose();
            ritual = null;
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
        // Direct Play in the isolated council uses the same player, music and transition as the portal.
        IEnumerator Start()
        {
            if (SceneManager.sceneCount != 1 || SceneManager.GetActiveScene() != gameObject.scene
                || FindFirstObjectByType<GuardianLevel>()) yield break;

            const string forest = "GuardianesDelUmbral";
            yield return SceneManager.LoadSceneAsync(forest, LoadSceneMode.Additive);
            var scene = SceneManager.GetSceneByName(forest);
            if (!scene.isLoaded) yield break;
            SceneManager.SetActiveScene(scene);
            yield return null; // Allow the forest's Start methods to run before the rehearsal cues.
            var level = FindFirstObjectByType<GuardianLevel>();
            if (level) level.RehearseFinale();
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
                && (e.keyCode == KeyCode.E || e.keyCode == KeyCode.Space);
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
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            return (keyboard != null && (keyboard.eKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
                || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0);
#endif
        }

        internal IEnumerator Perform(GuardianLevel level)
        {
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
            ritual = new DawnRitual(level, sparks, segundosPorEstrella, velocidadDeLumbre, vueltasDelCirculo);
            for (int i = 0; i < speakers.Length; i++)
            {
                while (player.SoundMenuOpen || Time.deltaTime <= 0) yield return null;
                line = i;
                progress = 0;
                var speaker = speakers[i];
                speaker.guardian.CrossFadeInFixedTime("Speak", .45f);
                PlayDialogue(speaker);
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
            foreach (var speaker in speakers) speaker.guardian.CrossFadeInFixedTime("Bless", .65f);
            Vector3 fromLight = wisp.position;
            Vector3 nearHeart = start + new Vector3(0, 1.95f, 1.65f);
            Vector3 sky = start + new Vector3(0, 18, 21);
            bool lifted = false, scattered = false;
            float nextGlow = 2.4f;
            PrepareAscent();
            for (float t = 0; t < 9.6f; t += Time.deltaTime)
            {
                float gather = Mathf.SmoothStep(0, 1, t / 2.4f);
                float lift = Mathf.SmoothStep(0, 1, (t - 2.4f) / 4.8f);
                float drift = Mathf.SmoothStep(0, 1, (t - 3.6f) / 6);
                float flare = Mathf.Exp(-Mathf.Pow((t - 2.4f) / .32f, 2));
                float charge = Mathf.SmoothStep(0, 1, (t - 6.1f) / 1.1f);
                dawn = Mathf.SmoothStep(0, 1, (t - 7.2f) / 2.4f);
                veil = .6f * flare + .12f * charge;
                camera.fieldOfView = wide - 8 + gather * 8 + flare * 5;
                Vector3 eyePath = start + new Vector3(0, 13.8f * lift, 10.8f * drift);
                player.transform.position = eyePath;
                Vector3 target = Vector3.Lerp(aim, center - Vector3.up * 1.6f, gather);
                target = Vector3.Lerp(target, sky, Mathf.SmoothStep(0, 1, (t - 2.4f) / 3.6f));
                player.LookAt(Vector3.Lerp(target, start + new Vector3(0, 11f, 33), dawn));
                if (!lifted && t >= 2.4f)
                {
                    lifted = true;
                    sparks.transform.position = nearHeart;
                    sparks.Play();
                }
                if (!lifted)
                    wisp.position = Vector3.Lerp(fromLight, nearHeart, gather)
                        + Vector3.right * (Mathf.Sin(gather * Mathf.PI) * 1.4f);
                else if (!scattered)
                {
                    // Trace a rising spiral in front of the player, then dissolve into the canopy.
                    wisp.position = Vector3.Lerp(nearHeart, sky, lift)
                        + new Vector3(2.4f * Mathf.Sin(lift * 2 * Mathf.PI), 2.3f * Mathf.Sin(lift * Mathf.PI), 0);
                    sparks.transform.position = wisp.position;
                    // Leave the glow in world space so the spiral hangs behind Lumbre.
                    if (t >= nextGlow && t < 7.2f)
                    {
                        nextGlow = t + .04f;
                        Glow(sparks, wisp.position, .55f + lift * 1.8f + charge * 2.8f, .24f);
                    }
                    if (t >= 7.2f)
                    {
                        scattered = true;
                        ScatterLight(sky);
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
            dawn = 1f;
            if (level.wispLight)
            {
                level.wispLight.intensity = normalIntensity;
                level.wispLight.range = normalRange;
            }
            traveler = null;
            body.enabled = wasEnabled;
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
            var speaker = speakers[line];
            float bodyHeight = Mathf.Max(65, ui.TextHeight(speaker.line, ui.CenterBody, 860));
            var panel = new Rect(width / 2 - 480, height - bodyHeight - 178, 960, bodyHeight + 150);
            ui.Panel(panel, .95f);
            ui.Label(new Rect(panel.x + 40, panel.y + 27, 880, 36), speaker.title, ui.CenterEyebrow);
            ui.Label(new Rect(panel.x + 50, panel.y + 65, 860, bodyHeight), speaker.line, ui.CenterBody);
            ui.Bar(new Rect(panel.center.x - 175, panel.yMax - 72, 350, 2), progress, GuardianUiTheme.Gold);
            string action = "Trazar " + DawnRitual.Names[line];
            ui.Label(new Rect(panel.x, panel.yMax - 62, panel.width, 30),
                progress >= 1 ? "E / ESPACIO / CLIC  ·  " + action : "Escuchando…", ui.CenterSmall);
        }
    }
}
