using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace GuardianesDelUmbral
{
    /// <summary>A manually paced story, a soul-led transfer and the visible awakening of one trial.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class GuardianEncounter : MonoBehaviour
    {
        const string DialogueEvent = "Play_Sequence_Container_Charla";
        const string AdvanceEvent = "Play_Cambio_de_txt";
        const string OrbitEvent = "Play_Giro_Lumbre";
        const string PlatformRiseEvent = "Play_Blend_Container_Parkur";
        // The platforms spend the first part of the reveal moving below ground.
        const float PlatformRiseSoundProgress = .6f;
        // The first shelter roof breaks the surface before the bare stepping stones do.
        const float ShelterRiseSoundProgress = .48f;
        // The last voiced syllable in the three SB_IA lines ends at 1.98 s.
        const float VoiceMinimumSeconds = 2.05f;

        [Range(0, 2)] public int stage;
        public GuardianLevel level;
        public GuardianInteractable guardian;
        public GuardianReleaseActor actor;
        public GuardianPlatformCourse course;
        public GuardianTrial trial;
        public Transform[] revealRoots = Array.Empty<Transform>();
        public Collider[] revealColliders = Array.Empty<Collider>();
        public GameObject[] rewardObjects = Array.Empty<GameObject>();
        public Transform[] approachPoints = Array.Empty<Transform>();
        public Vector3 buriedOffset = Vector3.down * 6f;
        [Tooltip("Usar las líneas del Inspector en lugar del relato de este guardián.")]
        [SerializeField] bool useCustomDialogue;
        [TextArea(2, 4)] public string[] dialogueLines = Array.Empty<string>();
        [Tooltip("0 keeps every page visible until the player chooses to continue.")]
        [Min(0f)] public float dialogueAutoSeconds;
        [Min(.3f)] public float minimumDialogueSeconds = 1.25f;
        [Min(.2f)] public float revealSeconds = 4.8f;
        [Tooltip("Safe ground before the first support, outside all emerging geometry.")]
        public Transform introductionPoint;
        [Tooltip("Scenery hidden during the transfer and restored when the trial ends.")]
        public Transform[] approachScenery = Array.Empty<Transform>();
        [Min(1f)] public float orbitSeconds = 3.2f;
        [Min(.2f)] public float retireSeconds = 2f;
        public bool IsStarting { get; private set; }
        public bool IsReady { get; private set; }
        public bool IsRetired { get; private set; }
        public bool IsRetiring { get; private set; }
        public int DialogueIndex { get; private set; } = -1;
        public bool CanAdvanceDialogue { get; private set; }
        public float DialogueProgress { get; private set; }
        public bool IsPresentingGuide { get; private set; }
        public string PresentationPhase { get; private set; }
        public float TransitFade { get; private set; }
        public float RiseProgress { get; private set; }
        public string CurrentDialogue => DialogueIndex >= 0 && DialogueIndex < dialogueLines.Length ? dialogueLines[DialogueIndex] : null;

        Vector3[] homePositions;
        bool[] colliderStates, rewardStates;
        bool initialized, revealStarted;
        int approachIndex;
        int resetVersion;
        GuardianPlayer lockedPlayer;
        bool controlBeforeIntro;
        Vector3 lookBeforeIntro;
        Camera captureCamera;
        RenderTexture outgoingView;
        GameObject dialogueEmitter;
        GameObject platformRiseEmitter;
        uint dialoguePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        uint orbitPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        uint platformRisePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;

        void Awake() { Initialize(); ResetEncounter(); }

        void Initialize()
        {
            if (initialized) return;
            if (!level) level = FindFirstObjectByType<GuardianLevel>();
            if (!useCustomDialogue || dialogueLines == null || dialogueLines.Length == 0) dialogueLines = StoryLines(stage);
            if (course) { course.encounter = this; course.stage = stage; }
            if (trial is GuardianFlameTrial && level && level.weather)
                level.weather.TrackRainSurfaces(revealRoots);
            homePositions = new Vector3[revealRoots.Length];
            for (int i = 0; i < revealRoots.Length; i++) if (revealRoots[i]) homePositions[i] = revealRoots[i].position;
            // Authored rings and arrows may use world coordinates. Make them follow their
            // pedestal before burying it, preserving the visible shape at the raised position.
            foreach (var root in revealRoots) if (root)
                foreach (var line in root.GetComponentsInChildren<LineRenderer>(true))
                {
                    if (!line.useWorldSpace) continue;
                    var points = new Vector3[line.positionCount];
                    line.GetPositions(points);
                    for (int i = 0; i < points.Length; i++) points[i] = line.transform.InverseTransformPoint(points[i]);
                    line.useWorldSpace = false;
                    line.SetPositions(points);
                }
            if (revealColliders.Length == 0)
            {
                var found = new HashSet<Collider>();
                foreach (var root in revealRoots) if (root)
                    foreach (var collider in root.GetComponentsInChildren<Collider>(true)) found.Add(collider);
                revealColliders = new Collider[found.Count]; found.CopyTo(revealColliders);
            }
            colliderStates = new bool[revealColliders.Length];
            for (int i = 0; i < revealColliders.Length; i++) if (revealColliders[i]) colliderStates[i] = revealColliders[i].enabled;
            if (rewardObjects.Length == 0 && course)
            {
                rewardObjects = new GameObject[course.rewards.Length];
                for (int i = 0; i < rewardObjects.Length; i++) if (course.rewards[i]) rewardObjects[i] = course.rewards[i].gameObject;
            }
            rewardStates = new bool[rewardObjects.Length];
            for (int i = 0; i < rewardObjects.Length; i++) if (rewardObjects[i]) rewardStates[i] = rewardObjects[i].activeSelf;
            initialized = true;
        }

        public void Begin()
        {
            if (IsStarting || IsReady || !level || level.Stage != stage) return;
            StartCoroutine(BeginRoutine());
        }

        IEnumerator BeginRoutine()
        {
            IsStarting = true;
            lockedPlayer = level.player;
            controlBeforeIntro = lockedPlayer && lockedPlayer.CanControl;
            if (lockedPlayer)
            {
                lookBeforeIntro = lockedPlayer.viewCamera ? lockedPlayer.viewCamera.transform.forward : lockedPlayer.transform.forward;
                lockedPlayer.CanControl = false;
            }
            if (actor) yield return actor.PrepareConversationRoutine();
            bool playedPageTurn = false;
            for (int line = 0; line < dialogueLines.Length; line++)
            {
                DialogueIndex = line;
                CanAdvanceDialogue = false;
                DialogueProgress = 0;
                // The second click in Cambio de txt falls at 140 ms. Let it clear before the next voice.
                if (playedPageTurn) yield return new WaitForSeconds(.18f);
                playedPageTurn = false;
                PlayDialoguePage();
                float minimum = Mathf.Max(minimumDialogueSeconds,
                    dialoguePlayingId == AkSoundEngine.AK_INVALID_PLAYING_ID ? .3f : VoiceMinimumSeconds);
                float elapsed = 0;
                bool released = false;
                while (true)
                {
                    yield return null;
                    if (Time.deltaTime <= 0f) continue;
                    elapsed += Time.deltaTime;
                    if (!AdvanceHeld()) released = true;
                    DialogueProgress = Mathf.Clamp01(elapsed / minimum);
                    CanAdvanceDialogue = released && DialogueProgress >= 1f;
                    // Holding E or the left mouse button cannot skip pages or carry through into the next page.
                    if (CanAdvanceDialogue && (!lockedPlayer || lockedPlayer.PointerLockFrame != Time.frameCount) && AdvancePressed())
                    {
                        playedPageTurn = PlayAdvanceSound();
                        break;
                    }
                    if (dialogueAutoSeconds > 0 && elapsed >= Mathf.Max(dialogueAutoSeconds, minimum)) break;
                }
            }
            CloseDialogueSound();
            DialogueIndex = -1;
            CanAdvanceDialogue = false;
            if (actor) yield return actor.FinishConversationRoutine(Summon);
            else Summon();
            if (!revealStarted) Summon();
            // Both jumping circuits reveal from underground. A trial such as Nara's
            // fixed memory altar can still start here without an unnecessary transfer.
            if (!trial || revealRoots.Length > 0) yield return GuideTransferRoutine();
            else { IsPresentingGuide = false; PresentationPhase = null; }
            IsReady = true;
            if (trial) trial.BeginTrial();
            level.RefreshInteractionContacts();
            IsStarting = false;
            RestorePlayerControl();
        }

        void PlayDialoguePage()
        {
            if (!AkSoundEngine.IsInitialized()) return;
            StopDialoguePage();
            if (!dialogueEmitter)
            {
                // Keep Wwise's playlist history local to this conversation, including after a reset.
                dialogueEmitter = new GameObject("Voz del guardián");
                dialogueEmitter.transform.SetParent(actor ? actor.transform : transform, false);
            }
            dialoguePlayingId = AkSoundEngine.PostEvent(DialogueEvent, dialogueEmitter);
        }

        bool PlayAdvanceSound()
        {
            if (!AkSoundEngine.IsInitialized()) return false;
            var emitter = lockedPlayer && lockedPlayer.viewCamera ? lockedPlayer.viewCamera.gameObject : gameObject;
            return AkSoundEngine.PostEvent(AdvanceEvent, emitter) != AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void StopDialoguePage()
        {
            if (dialoguePlayingId == AkSoundEngine.AK_INVALID_PLAYING_ID) return;
            if (AkSoundEngine.IsInitialized()) AkSoundEngine.StopPlayingID(dialoguePlayingId, 80);
            dialoguePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void CloseDialogueSound()
        {
            StopDialoguePage();
            if (dialogueEmitter) Destroy(dialogueEmitter);
            dialogueEmitter = null;
        }

        void Summon()
        {
            if (revealStarted) return;
            revealStarted = true;
            IsPresentingGuide = true;
            PresentationPhase = "soul";
            Vector3 soulOrigin = actor ? actor.transform.position + Vector3.up * 1.6f + actor.transform.forward * .45f
                : guardian ? guardian.transform.position + Vector3.up * .7f : transform.position + Vector3.up * 2f;
            level.SummonGuide(soulOrigin);
        }

        void SetApproachScenery(bool visible)
        {
            foreach (var item in approachScenery)
                if (item) item.gameObject.SetActive(visible);
        }

        void StopOrbit()
        {
            if (orbitPlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(orbitPlayingId, 45);
            orbitPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        IEnumerator OrbitGuide(GuardianPlayer player)
        {
            const float radius = 1.5f;
            const float approachSeconds = 1.1f;
            // LookAt turns the whole player. Keep the orbit fixed in the original frame.
            Vector3 forward = player.transform.forward;
            Vector3 eye = player.viewCamera ? player.viewCamera.transform.position : player.transform.position + Vector3.up * 1.65f;
            Vector3 center = eye - Vector3.up * .12f;
            Vector3 front = center + forward * radius;
            Vector3 flightStart = level.wisp ? level.wisp.position : front;
            Vector3 lookFrom = player.viewCamera ? player.viewCamera.transform.forward : forward;
            for (float t = 0; t < approachSeconds; t += Time.deltaTime)
            {
                float eased = Mathf.SmoothStep(0, 1, t / approachSeconds);
                PresentGuide(Vector3.Lerp(flightStart, front, eased) + Vector3.up * Mathf.Sin(eased * Mathf.PI) * .22f);
                player.LookAt(eye + Vector3.Slerp(lookFrom, front - eye, eased));
                yield return null;
            }

            PresentationPhase = "orbit";
            // A single mono sound follows Lumbre in 3D through both side passes and the lift.
            if (level.wisp && AkSoundEngine.IsInitialized())
            {
                var emitter = level.wisp.gameObject;
                if (!emitter.TryGetComponent<AkGameObj>(out _)) emitter.AddComponent<AkGameObj>();
                AkSoundEngine.SetObjectPosition(emitter, level.wisp);
                orbitPlayingId = AkSoundEngine.PostEvent(OrbitEvent, emitter);
            }
            bool orbitPaused = false;
            float duration = Mathf.Max(1f, orbitSeconds);
            const float riseSeconds = 1.3f;
            float riseStart = duration - .48f;
            const float centerOffset = .22f; // Within the player's 82 degree pitch limit.
            Vector3 apex = Vector3.up * 1.45f + forward * centerOffset;

            // Keep both side passes. As the second one ends, tilt up without spinning the horizon.
            for (float t = 0; t < riseStart + riseSeconds; t += Time.deltaTime)
            {
                if (player.SoundMenuOpen != orbitPaused && orbitPlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID)
                {
                    orbitPaused = player.SoundMenuOpen;
                    AkSoundEngine.ExecuteActionOnPlayingID(orbitPaused ? AkActionOnEventType.AkActionOnEventType_Pause
                        : AkActionOnEventType.AkActionOnEventType_Resume, orbitPlayingId, 20);
                }
                float progress = Mathf.Clamp01(t / duration);
                float angle = Mathf.SmoothStep(0f, 360f, progress);
                Vector3 radial = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                Vector3 orb = center + radial * radius + Vector3.up * (.08f * Mathf.Sin(2f * angle * Mathf.Deg2Rad));
                Vector3 look = center + Quaternion.AngleAxis(OrbitLookYaw(progress), Vector3.up) * forward * radius;
                float lift = Mathf.SmoothStep(0f, 1f, (t - riseStart) / riseSeconds);
                PresentGuide(eye + Vector3.Slerp(orb - eye, apex, lift));
                player.LookAt(eye + Vector3.Slerp(look - eye, apex, lift));
                yield return null;
            }

            StopOrbit();
            // Capture the upward view as soon as Lumbre reaches the center of the frame.
            player.LookAt(eye + apex);
            PresentGuide(eye + apex);
            if (player.viewCamera && CameraCaptureBridge.enabled)
            {
                captureCamera = player.viewCamera;
                CameraCaptureBridge.AddCaptureAction(captureCamera, CaptureView);
            }
            yield return null;
            StopCapture();

            yield return EnterTrial(player, forward, apex);
        }

        IEnumerator EnterTrial(GuardianPlayer player, Vector3 forward, Vector3 apex)
        {
            PresentationPhase = "transfer";
            SetApproachScenery(false);
            Vector3 destination = IntroductionPosition();
            Vector3 viewTarget = RevealLookTarget();
            // Keep the sky and the light aligned. Turn toward the trial only on the way down.
            player.RespawnAt(destination, Quaternion.LookRotation(forward));
            Vector3 eye = player.viewCamera ? player.viewCamera.transform.position : destination + Vector3.up * 1.65f;
            player.LookAt(eye + apex);
            level.ResetCourseGuide(eye + apex, moveParticles: true);
            level.RefreshInteractionContacts();

            const float blendSeconds = .32f;
            for (float t = 0; outgoingView && t < blendSeconds; t += Time.deltaTime)
            {
                TransitFade = Mathf.SmoothStep(1f, 0f, t / blendSeconds);
                yield return null;
            }
            ClearTransition();

            Vector3 facing = Vector3.ProjectOnPlane(viewTarget - eye, Vector3.up);
            if (facing.sqrMagnitude < .01f) facing = forward;
            float turn = Vector3.SignedAngle(forward, facing, Vector3.up);
            Vector3 arrival = destination + facing.normalized * 2.1f + Vector3.up * 1.9f;
            Vector3 endApex = Quaternion.AngleAxis(turn, Vector3.up) * apex;
            float descentSeconds = Mathf.Max(1.35f, Mathf.Abs(turn) / 75f);
            for (float t = 0; t < descentSeconds; t += Time.deltaTime)
            {
                float eased = Mathf.SmoothStep(0f, 1f, t / descentSeconds);
                Quaternion yaw = Quaternion.AngleAxis((eased - 1f) * turn, Vector3.up);
                PresentGuide(eye + yaw * Vector3.Slerp(endApex, arrival - eye, eased));
                player.LookAt(eye + yaw * Vector3.Slerp(endApex, viewTarget - eye, eased));
                yield return null;
            }
            PresentGuide(arrival);
            player.LookAt(viewTarget);
        }

        static float OrbitLookYaw(float progress)
        {
            const float glance = 60f;
            if (progress < .3f) return Mathf.SmoothStep(0f, glance, progress / .3f);
            if (progress < .7f) return Mathf.SmoothStep(glance, -glance, (progress - .3f) / .4f);
            return Mathf.SmoothStep(-glance, 0f, (progress - .7f) / .3f);
        }

        IEnumerator GuideTransferRoutine()
        {
            var player = lockedPlayer;
            if (!player)
            {
                SetApproachScenery(false);
                PresentationPhase = "reveal";
                yield return RevealRoutine();
                IsPresentingGuide = false; PresentationPhase = null;
                yield break;
            }
            yield return OrbitGuide(player);
            PresentationPhase = "reveal";
            yield return new WaitForSeconds(.7f);
            yield return RevealRoutine();
            // Give the final support and its orb time to settle before input starts moving the view.
            yield return new WaitForSeconds(1f);
            if (course && course.landings.Length > 0 && course.landings[0])
                level.ResetCourseGuide(course.landings[0].position + Vector3.up * course.guideHeight);
            else if (trial is GuardianFlameTrial flame && flame.parkour && flame.parkour.landings.Length > 0
                && flame.parkour.landings[0])
                level.ResetCourseGuide(flame.parkour.landings[0].position + Vector3.up * 1.4f);
            IsPresentingGuide = false;
            PresentationPhase = null;
        }

        Vector3 IntroductionPosition()
        {
            if (introductionPoint) return introductionPoint.position;
            if (course && course.entryRoute.Length > 0)
            {
                var point = course.entryRoute[course.entryRoute.Length - 1];
                if (point) return point.position - Vector3.up * course.guideHeight + Vector3.up * .06f;
            }
            if (course && course.startPoint)
                return course.startPoint.position - course.startPoint.forward * 3.5f;
            return lockedPlayer ? lockedPlayer.transform.position : transform.position;
        }

        Vector3 RevealLookTarget()
        {
            bool flameCourse = !course && trial is GuardianFlameTrial;
            Transform[] points = course ? course.landings
                : trial is GuardianFlameTrial flame && flame.parkour ? flame.parkour.landings : Array.Empty<Transform>();
            if (points.Length == 0) return transform.position + transform.forward * 6f;
            // From the west opening, frame the source through its clear span. Looking
            // farther along this route would put a shelter pillar directly in the view.
            int index = flameCourse ? 0 : Mathf.Min(2, points.Length - 1);
            var landing = points[index];
            if (!landing) return transform.position + transform.forward * 6f;
            Vector3 target = landing.position;
            // Before reveal, landing transforms are below ground. Frame their final positions instead.
            for (int i = 0; i < revealRoots.Length; i++)
                if (revealRoots[i] && (landing == revealRoots[i] || landing.IsChildOf(revealRoots[i])))
                { target += homePositions[i] - revealRoots[i].position; break; }
            return target + Vector3.up * (flameCourse ? 1.5f : .75f);
        }

        void PresentGuide(Vector3 position)
        {
            if (level && level.wisp) level.wisp.position = position;
        }

        void RestorePlayerControl(bool restoreView = false)
        {
            RiseProgress = 0f;
            StopOrbit();
            StopPlatformRise();
            if (!lockedPlayer) return;
            if (restoreView && lockedPlayer.viewCamera)
                lockedPlayer.LookAt(lockedPlayer.viewCamera.transform.position + lookBeforeIntro);
            lockedPlayer.CanControl = controlBeforeIntro;
            lockedPlayer = null;
        }

        public static string[] StoryLines(int stage)
        {
            if (stage == 0) return new[]
            {
                "Soy Aren. Por cada árbol que nacía en el bosque, una brasa se encendía entre mis raíces.",
                "La noche en que cayó el Umbral, mi corteza se volvió piedra. De aquel millar de fuegos, todavía oigo tres latir bajo la ceniza.",
                "Esta pequeña se llama Lumbre. Durmió en el hueco de mi pecho durante cien inviernos. Hoy, al oír tus pasos, abrió los ojos."
            };
            if (stage == 1) return new[]
            {
                "Soy Nara. Guardo los nombres que el bosque ha perdido. Hacía siglos que estas piedras no susurraban el de Aren.",
                "En la cripta duermen tres cantos. El origen suena a lluvia sobre la primera hoja. La pérdida, al vuelo de la última ave.",
                "Y el regreso… Ese canto siempre tuvo dos voces. Una despierta en las runas. La otra, en vos."
            };
            return new[]
            {
                "Soy Elian. Llevo tantas noches velando el Umbral que ya no recuerdo de qué color era el alba.",
                "La tormenta se llevó todos mis fuegos salvo uno. Bajo los arcos de piedra, esta llama aún recobra el aliento.",
                "Dos braseros y un altar aguardan su luz. Dice la vieja canción que, cuando ardan los tres, el sol recordará el camino a casa."
            };
        }

        IEnumerator RevealRoutine()
        {
            bool raisingPlatforms = revealRoots.Length > 0 && (course || trial is GuardianFlameTrial);
            bool playRiseSound = raisingPlatforms;
            float soundProgress = trial is GuardianFlameTrial ? ShelterRiseSoundProgress : PlatformRiseSoundProgress;
            foreach (var root in revealRoots) if (root) root.gameObject.SetActive(true);
            for (float elapsed = 0; elapsed < revealSeconds; elapsed += Time.deltaTime)
            {
                float progress = elapsed / revealSeconds;
                if (raisingPlatforms) RiseProgress = progress;
                for (int i = 0; i < revealRoots.Length; i++) if (revealRoots[i])
                {
                    float stagger = revealRoots.Length > 1 ? (float)i / (revealRoots.Length - 1) * .3f : 0f;
                    float amount = Mathf.SmoothStep(0, 1, (progress - stagger) / (1f - stagger));
                    revealRoots[i].position = homePositions[i] + buriedOffset * (1f - amount);
                }
                if (playRiseSound && progress >= soundProgress)
                {
                    playRiseSound = false;
                    PlayPlatformRise();
                }
                yield return null;
            }
            RiseProgress = 0f;
            for (int i = 0; i < revealRoots.Length; i++) if (revealRoots[i]) revealRoots[i].position = homePositions[i];
            for (int i = 0; i < revealColliders.Length; i++) if (revealColliders[i]) revealColliders[i].enabled = colliderStates[i];
            for (int i = 0; i < rewardObjects.Length; i++) if (rewardObjects[i]) rewardObjects[i].SetActive(rewardStates[i]);
            Physics.SyncTransforms();
            if (course) { course.ResetCourse(); course.PrepareCourseFromStart(); }
            level.RefreshInteractionContacts();
        }

        void PlayPlatformRise()
        {
            if (!AkSoundEngine.IsInitialized()) return;

            using var positions = new AkPositionArray((uint)revealRoots.Length);
            for (int i = 0; i < revealRoots.Length; i++)
            {
                var root = revealRoots[i];
                if (root) positions.Add(homePositions[i], root.forward, root.up);
            }
            if (positions.Count == 0) return;

            if (!platformRiseEmitter)
            {
                platformRiseEmitter = new GameObject("Subida de plataformas");
                platformRiseEmitter.transform.SetParent(transform, false);
                platformRiseEmitter.AddComponent<AkGameObj>();
            }

            // Give the whole course one playback of the layered event, with a position for each platform.
            var result = AkSoundEngine.SetMultiplePositions(platformRiseEmitter, positions, (ushort)positions.Count,
                AkMultiPositionType.MultiPositionType_MultiDirections);
            if (result == AKRESULT.AK_Success)
                platformRisePlayingId = AkSoundEngine.PostEvent(PlatformRiseEvent, platformRiseEmitter);
        }

        void StopPlatformRise()
        {
            if (platformRisePlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(platformRisePlayingId, 80);
            platformRisePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        public Transform ApproachTarget(Vector3 playerPosition)
        {
            if (approachPoints.Length > 0)
            {
                while (approachIndex < approachPoints.Length && (!approachPoints[approachIndex]
                    || Vector3.Distance(playerPosition, approachPoints[approachIndex].position) < 3.2f)) approachIndex++;
                if (approachIndex < approachPoints.Length) return approachPoints[approachIndex];
            }
            return guardian ? guardian.transform : transform;
        }

        public IEnumerator RetireTrialRoutine()
        {
            Initialize();
            if (!IsReady || IsRetired) yield break;
            if (IsRetiring) { while (IsRetiring) yield return null; yield break; }
            if (trial) { trial.RetireTrial(); IsRetired = true; yield break; }
            int run = resetVersion;
            IsRetiring = true;
            // The player returned to the guardian before this begins. The completed trial no longer blocks
            // the guardian's walking path, while its completion flags remain available to the HUD.
            foreach (var collider in revealColliders) if (collider) collider.enabled = false;
            foreach (var reward in rewardObjects) if (reward) reward.SetActive(false);
            Physics.SyncTransforms();
            for (float elapsed = 0; elapsed < retireSeconds && run == resetVersion; elapsed += Time.deltaTime)
            {
                float amount = Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / Mathf.Max(.2f, retireSeconds)));
                for (int i = 0; i < revealRoots.Length; i++) if (revealRoots[i])
                    revealRoots[i].position = homePositions[i] + buriedOffset * amount;
                yield return null;
            }
            if (run != resetVersion) yield break;
            for (int i = 0; i < revealRoots.Length; i++) if (revealRoots[i])
            { revealRoots[i].position = homePositions[i] + buriedOffset; revealRoots[i].gameObject.SetActive(false); }
            IsRetiring = false; IsRetired = true;
            SetApproachScenery(true);
            Physics.SyncTransforms();
            if (level) level.RefreshInteractionContacts();
        }

        public void ResetEncounter()
        {
            Initialize(); resetVersion++; StopAllCoroutines();
            CloseDialogueSound();
            RestorePlayerControl(restoreView: true);
            ClearTransition();
            IsPresentingGuide = false; PresentationPhase = null;
            CanAdvanceDialogue = false; DialogueProgress = 0;
            IsStarting = IsReady = revealStarted = false; DialogueIndex = -1; approachIndex = 0;
            IsRetired = IsRetiring = false;
            SetApproachScenery(true);
            for (int i = 0; i < revealColliders.Length; i++) if (revealColliders[i]) revealColliders[i].enabled = false;
            for (int i = 0; i < rewardObjects.Length; i++) if (rewardObjects[i]) rewardObjects[i].SetActive(false);
            for (int i = 0; i < revealRoots.Length; i++) if (revealRoots[i])
            { revealRoots[i].position = homePositions[i] + buriedOffset; revealRoots[i].gameObject.SetActive(false); }
            if (course) course.ResetCourse();
            if (trial) trial.ResetTrial();
        }

        void OnDisable()
        {
            StopAllCoroutines();
            CloseDialogueSound();
            RestorePlayerControl(restoreView: true);
            ClearTransition();
            IsPresentingGuide = false; PresentationPhase = null;
        }

        void CaptureView(RenderTargetIdentifier source, CommandBuffer commands)
        {
            if (!captureCamera || outgoingView) return;
            outgoingView = RenderTexture.GetTemporary(captureCamera.pixelWidth, captureCamera.pixelHeight, 0);
            commands.Blit(source, outgoingView);
        }

        void StopCapture()
        {
            if (captureCamera) CameraCaptureBridge.RemoveCaptureAction(captureCamera, CaptureView);
            captureCamera = null;
        }

        void ClearTransition()
        {
            StopCapture();
            TransitFade = 0f;
            if (outgoingView) RenderTexture.ReleaseTemporary(outgoingView);
            outgoingView = null;
        }

        void OnGUI()
        {
            if (!outgoingView || TransitFade <= 0f || Event.current.type != EventType.Repaint) return;
            int depth = GUI.depth;
            GUI.depth = 1000;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), outgoingView,
                ScaleMode.StretchToFill, true, 0, new Color(1f, 1f, 1f, TransitFade), 0, 0);
            GUI.depth = depth;
        }

        static bool AdvanceHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.eKey.isPressed)
                || (Mouse.current != null && Mouse.current.leftButton.isPressed);
#else
            return Input.GetKey(KeyCode.E) || Input.GetMouseButton(0);
#endif
        }

        internal static bool AdvancePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(0);
#endif
        }
    }
}
