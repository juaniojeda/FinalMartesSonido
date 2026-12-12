using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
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
        [TextArea(2, 4)] public string[] dialogueLines = Array.Empty<string>();
        [Tooltip("0 keeps every page visible until the player chooses to continue.")]
        [Min(0f)] public float dialogueAutoSeconds;
        [Min(.3f)] public float minimumDialogueSeconds = 1.25f;
        [Min(.2f)] public float revealSeconds = 4.8f;
        [Tooltip("Safe ground before the first support, outside all emerging geometry.")]
        public Transform introductionPoint;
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
        public string CurrentDialogue => DialogueIndex >= 0 && DialogueIndex < dialogueLines.Length ? dialogueLines[DialogueIndex] : null;

        Vector3[] homePositions;
        bool[] colliderStates, rewardStates;
        bool initialized, revealStarted;
        int approachIndex;
        int resetVersion;
        GuardianPlayer lockedPlayer;
        bool controlBeforeIntro;
        Quaternion cameraRotationBeforeIntro;
        GameObject dialogueEmitter;
        uint dialoguePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;

        void Awake() { Initialize(); ResetEncounter(); }

        void Initialize()
        {
            if (initialized) return;
            if (!level) level = FindFirstObjectByType<GuardianLevel>();
            if (dialogueLines == null || dialogueLines.Length == 0) dialogueLines = StoryLines(stage);
            if (course) { course.encounter = this; course.stage = stage; }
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
                if (lockedPlayer.viewCamera) cameraRotationBeforeIntro = lockedPlayer.viewCamera.transform.localRotation;
                lockedPlayer.CanControl = false;
            }
            if (actor) yield return actor.PrepareConversationRoutine();
            for (int line = 0; line < dialogueLines.Length; line++)
            {
                DialogueIndex = line;
                CanAdvanceDialogue = false;
                DialogueProgress = 0;
                PlayDialoguePage();
                float elapsed = 0;
                bool released = false;
                while (true)
                {
                    yield return null;
                    elapsed += Time.deltaTime;
                    if (!AdvanceHeld()) released = true;
                    DialogueProgress = Mathf.Clamp01(elapsed / Mathf.Max(.3f, minimumDialogueSeconds));
                    CanAdvanceDialogue = released && DialogueProgress >= 1f;
                    // A held E/Space cannot skip pages or carry through into the next page.
                    if (CanAdvanceDialogue && AdvancePressed())
                    {
                        PlayAdvanceSound();
                        break;
                    }
                    if (dialogueAutoSeconds > 0 && elapsed >= Mathf.Max(dialogueAutoSeconds, minimumDialogueSeconds)) break;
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

        void PlayAdvanceSound()
        {
            if (!AkSoundEngine.IsInitialized()) return;
            var emitter = lockedPlayer && lockedPlayer.viewCamera ? lockedPlayer.viewCamera.gameObject : gameObject;
            AkSoundEngine.PostEvent(AdvanceEvent, emitter);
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

        IEnumerator GuideTransferRoutine()
        {
            var player = lockedPlayer;
            if (!player)
            {
                PresentationPhase = "reveal";
                yield return RevealRoutine();
                IsPresentingGuide = false; PresentationPhase = null;
                yield break;
            }
            Vector3 forward = player.transform.forward;
            Vector3 right = player.transform.right;
            Vector3 eye = player.viewCamera ? player.viewCamera.transform.position : player.transform.position + Vector3.up * 1.65f;
            Vector3 lookFrom = eye + (player.viewCamera ? player.viewCamera.transform.forward : forward) * 4f;
            // A small circle above the head stays within the upward-facing camera; it never spins the camera in yaw.
            Vector3 orbitCenter = player.transform.position + Vector3.up * 3f + forward * .28f;
            Vector3 orbitStart = orbitCenter + forward * .58f;
            Vector3 flightStart = level.wisp ? level.wisp.position : orbitStart;
            for (float t = 0; t < 1.1f; t += Time.deltaTime)
            {
                float eased = Mathf.SmoothStep(0, 1, t / 1.1f);
                PresentGuide(Vector3.Lerp(flightStart, orbitStart, eased) + Vector3.up * Mathf.Sin(eased * Mathf.PI) * .45f);
                player.LookAt(Vector3.Lerp(lookFrom, orbitCenter, eased));
                yield return null;
            }
            PresentationPhase = "orbit";
            player.LookAt(orbitCenter);
            for (float t = 0; t < orbitSeconds; t += Time.deltaTime)
            {
                float angle = t / Mathf.Max(1f, orbitSeconds) * Mathf.PI * 4f;
                Vector3 circle = forward * Mathf.Cos(angle) + right * Mathf.Sin(angle);
                PresentGuide(orbitCenter + circle * .58f + Vector3.up * Mathf.Sin(angle * 2f) * .08f);
                yield return null;
            }
            PresentationPhase = "transfer";
            for (float t = 0; t < .4f; t += Time.deltaTime)
            { TransitFade = Mathf.SmoothStep(0, 1, t / .4f); yield return null; }
            TransitFade = 1;
            Vector3 destination = IntroductionPosition();
            Vector3 viewTarget = RevealLookTarget();
            Vector3 facing = viewTarget - destination; facing.y = 0;
            Quaternion rotation = facing.sqrMagnitude > .01f ? Quaternion.LookRotation(facing) : player.transform.rotation;
            // This is the one intentional teleport: it happens before any stone begins rising.
            player.RespawnAt(destination, rotation);
            player.LookAt(viewTarget);
            Vector3 guideArrival = destination + player.transform.forward * 2.1f + Vector3.up * 1.9f;
            level.ResetCourseGuide(guideArrival);
            level.RefreshInteractionContacts();
            for (float t = 0; t < .6f; t += Time.deltaTime)
            { TransitFade = 1f - Mathf.SmoothStep(0, 1, t / .6f); yield return null; }
            TransitFade = 0;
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

        void RestorePlayerControl()
        {
            if (!lockedPlayer) return;
            lockedPlayer.CanControl = controlBeforeIntro;
            lockedPlayer = null;
        }

        public static string[] StoryLines(int stage)
        {
            if (stage == 0) return new[]
            {
                "Acercate, caminante. Soy Aren. Antes de estas ruinas, el bosque guardaba una brasa por cada vida que nacía bajo sus ramas.",
                "La noche en que cayó el Umbral, nos quedamos para protegerlo. Encerraron nuestra fuerza en piedra y dispersaron las brasas. Desde entonces, ningún amanecer vuelve a ser el mismo.",
                "Pero una luz se negó a apagarse. La llamamos Lumbre. Conservé su último destello junto a mi corazón, esperando a alguien capaz de llevarlo más allá de estas raíces.",
            };
            if (stage == 1) return new[]
            {
                "Aren no olvidó nuestra promesa. Soy Nara, guardiana de los nombres que descansan aquí.",
                "Estas piedras guardan tres recuerdos: el origen, la pérdida y el regreso. Cuando cayó el Umbral, sus voces quedaron separadas.",
                "Devolveles su orden y podré apartar las raíces del santuario. Elian todavía resiste al otro lado."
            };
            return new[]
            {
                "Aren y Nara siguen en pie… Entonces todavía hay esperanza. Soy Elian, el último guardián del Umbral.",
                "Sostuve esta puerta para que los demás escaparan. La tormenta apagó el altar, pero conservé una última llama.",
                "Saltá entre las piedras y encendé los braseros antes de que la lluvia apague tu antorcha. Los techos protegen la llama."
            };
        }

        IEnumerator RevealRoutine()
        {
            foreach (var root in revealRoots) if (root) root.gameObject.SetActive(true);
            for (float elapsed = 0; elapsed < revealSeconds; elapsed += Time.deltaTime)
            {
                for (int i = 0; i < revealRoots.Length; i++) if (revealRoots[i])
                {
                    float stagger = revealRoots.Length > 1 ? (float)i / (revealRoots.Length - 1) * .3f : 0f;
                    float amount = Mathf.SmoothStep(0, 1, Mathf.Clamp01((elapsed / revealSeconds - stagger) / (1f - stagger)));
                    revealRoots[i].position = homePositions[i] + buriedOffset * (1f - amount);
                }
                yield return null;
            }
            for (int i = 0; i < revealRoots.Length; i++) if (revealRoots[i]) revealRoots[i].position = homePositions[i];
            for (int i = 0; i < revealColliders.Length; i++) if (revealColliders[i]) revealColliders[i].enabled = colliderStates[i];
            for (int i = 0; i < rewardObjects.Length; i++) if (rewardObjects[i]) rewardObjects[i].SetActive(rewardStates[i]);
            Physics.SyncTransforms();
            if (course) { course.ResetCourse(); course.PrepareCourseFromStart(); }
            level.RefreshInteractionContacts();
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
            IsRetiring = false; IsRetired = true; Physics.SyncTransforms();
            if (level) level.RefreshInteractionContacts();
        }

        public void ResetEncounter()
        {
            Initialize(); resetVersion++; StopAllCoroutines();
            CloseDialogueSound();
            if (lockedPlayer && lockedPlayer.viewCamera)
            {
                // Keep the controller pitch synchronized if restart cancels a presentation.
                lockedPlayer.viewCamera.transform.localRotation = cameraRotationBeforeIntro;
                lockedPlayer.LookAt(lockedPlayer.viewCamera.transform.position + lockedPlayer.viewCamera.transform.forward * 5f);
            }
            RestorePlayerControl();
            IsPresentingGuide = false; PresentationPhase = null; TransitFade = 0;
            CanAdvanceDialogue = false; DialogueProgress = 0;
            IsStarting = IsReady = revealStarted = false; DialogueIndex = -1; approachIndex = 0;
            IsRetired = IsRetiring = false;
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
            RestorePlayerControl();
            IsPresentingGuide = false; TransitFade = 0;
        }

        void OnGUI()
        {
            if (TransitFade <= 0) return;
            int depth = GUI.depth; Color color = GUI.color; Matrix4x4 matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            GUI.depth = -1000; GUI.color = new Color(.018f, .038f, .043f, TransitFade);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = color; GUI.depth = depth; GUI.matrix = matrix;
        }

        static bool AdvanceHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && (Keyboard.current.eKey.isPressed || Keyboard.current.spaceKey.isPressed);
#else
            return Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space);
#endif
        }

        static bool AdvancePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space);
#endif
        }
    }
}
