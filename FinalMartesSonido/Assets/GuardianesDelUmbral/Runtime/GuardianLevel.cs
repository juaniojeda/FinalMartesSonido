using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace GuardianesDelUmbral
{
    [Serializable]
    public sealed class GuardianGuidePoint
    {
        public Transform point;
        public int stage;
        public GuardianInteractable waitFor;
    }

    public sealed class GuardianLevel : MonoBehaviour
    {
        const string ParticlePickupEvent = "Play_Particula_pick_up";
        const string GuardianFocusEvent = "Play_LiberarGuardianes";
        const string GuideFlightEvent = "Play_Movimiento_Part_culo";
        const string GuideSwitchGroup = "Particulas";

        internal static bool ArrivingFromLobby;
        const string FinaleScene = "ConcilioDelAlba";
        [Header("Marcas del desenlace · asignación opcional")]
        // Preserve the serialized field names and scene bindings as the score starts earlier.
        [Tooltip("Entrada musical al encender el primer brasero.")]
        public UnityEvent onAltarLit = new UnityEvent();
        [Tooltip("Segunda entrada al encender el segundo brasero.")]
        public UnityEvent onElianFreed = new UnityEvent();
        [Tooltip("La música crece al liberar a Elian, antes de cruzar el portal.")]
        public UnityEvent onPortalCrossed = new UnityEvent();
        public UnityEvent onJourneyReset = new UnityEvent();
        [Header("Recorrido")]
        public GuardianPlayer player;
        public GuardianGalaxyPortal finalPortal;
        public RainBiomeController weather;
        public GuardianPlatformCourse platformCourse;
        public GuardianEncounter[] encounters = Array.Empty<GuardianEncounter>();
        public GuardianReleaseActor[] actors = Array.Empty<GuardianReleaseActor>();
        public GuardianInteractable[] interactions = Array.Empty<GuardianInteractable>();
        public Transform[] guideRoute = Array.Empty<Transform>();
        public GuardianGuidePoint[] guidePoints = Array.Empty<GuardianGuidePoint>();
        public Transform wisp;
        public Light wispLight;
        public Transform[] guardianVisuals = Array.Empty<Transform>();
        public Renderer[] sealVisuals = Array.Empty<Renderer>();
        public GameObject[] gates = Array.Empty<GameObject>();
        public Transform spawnPoint;
        public float interactionDistance = 3.4f;
        public float guardianHoldSeconds = 2.1f;
        public float guideSpeed = 4.8f;
        public float guideWaitDistance = 9f;
        public bool useNavigation = true;
        [Min(.5f)] public float guideHoverHeight = 2.5f;
        [Min(.1f)] public float guideRepathInterval = .6f;
        public Color guideColor = new Color(1f, .66f, .13f);

        public int Stage { get; private set; }
        public int FreedCount { get; private set; }
        public int MemoryCount { get; private set; }
        public int SequenceCount { get; private set; }
        public int WardCount { get; private set; }
        public bool Completed { get; private set; }
        public bool IsReleasingGuardian { get; private set; }
        public GuardianEncounter ActiveEncounter => Stage >= 0 && Stage < encounters.Length ? encounters[Stage] : null;
        public GuardianPlatformCourse ActiveCourse => ActiveEncounter ? ActiveEncounter.course : Stage == 0 ? platformCourse : null;
        public GuardianTrial ActiveTrial => ActiveEncounter ? ActiveEncounter.trial : null;
        bool TrialSatisfied => ActiveTrial ? ActiveTrial.IsComplete : !ActiveCourse || ActiveCourse.IsComplete;
        public bool IsIntroducingGuardian => ActiveEncounter && ActiveEncounter.IsStarting;
        public bool GuideSummoned { get; private set; }

        GuardianInteractable focused;
        float holdProgress;
        bool holdingRelease;
        uint? focusPlayingId;
        float HeldAmount => holdingRelease ? Mathf.Clamp01(holdProgress / Mathf.Max(.01f, guardianHoldSeconds)) : 0f;
        string notice;
        float noticeUntil;
        int guideIndex;
        int guideStage = -1;
        Vector3 wispBase;
        Vector3 wispHome;
        uint guidePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        bool guideMoving;
        bool sentGuideMoving;
        NavMeshPath guidePath;
        Vector3[] guideCorners = Array.Empty<Vector3>();
        int guideCornerIndex;
        Transform navigationTarget;
        Vector3 navigationTargetPosition;
        float nextGuideRepath;
        bool guideHasPath;
        Vector3[] guardianPositions;
        Vector3[] gatePositions;
        Collider[][] gateColliders;
        bool[][] gateColliderStates;
        bool[] gateActiveStates;
        Renderer[][] gateRenderers;
        bool[][] gateRendererStates;
        MaterialPropertyBlock[][] gatePropertyBlocks;
        static readonly string[] gateColorProperties = { "_UnlitColor", "_BaseColor", "_Color" };
        GuardianUiTheme ui;
        GuardianFinale finale;
        bool crossing;
        float lobbyVeil, portalVeil, originalFov;
        static readonly string[] uiAreaNames = { "JARDÍN DE LAS BRASAS", "CRIPTA DE LOS ECOS", "SANTUARIO DEL ALBA", "EL UMBRAL DESPIERTA" };

        void Start()
        {
            if (!player) player = FindFirstObjectByType<GuardianPlayer>();
            if (ArrivingFromLobby && player) StartCoroutine(EnterForest());
            ArrivingFromLobby = false;
            if (!platformCourse) platformCourse = FindFirstObjectByType<GuardianPlatformCourse>();
            if (player && spawnPoint) player.spawnPoint = spawnPoint;
            if (interactions == null || interactions.Length == 0)
                interactions = FindObjectsByType<GuardianInteractable>(FindObjectsSortMode.None);
            RefreshInteractionContacts();
            if (wisp) wispHome = wispBase = wisp.position;
            GuideSummoned = encounters.Length == 0;
            if (wisp) wisp.gameObject.SetActive(GuideSummoned);
            guardianPositions = new Vector3[guardianVisuals.Length];
            for (int i = 0; i < guardianVisuals.Length; i++)
                if (guardianVisuals[i]) guardianPositions[i] = guardianVisuals[i].localPosition;
            gatePositions = new Vector3[gates.Length];
            gateColliders = new Collider[gates.Length][];
            gateColliderStates = new bool[gates.Length][];
            gateActiveStates = new bool[gates.Length];
            gateRenderers = new Renderer[gates.Length][];
            gateRendererStates = new bool[gates.Length][];
            gatePropertyBlocks = new MaterialPropertyBlock[gates.Length][];
            for (int i = 0; i < gates.Length; i++)
            {
                if (!gates[i]) continue;
                gatePositions[i] = gates[i].transform.position;
                gateActiveStates[i] = gates[i].activeSelf;
                gateColliders[i] = gates[i].GetComponentsInChildren<Collider>(true);
                gateColliderStates[i] = new bool[gateColliders[i].Length];
                for (int c = 0; c < gateColliders[i].Length; c++)
                    gateColliderStates[i][c] = gateColliders[i][c].enabled;
                gateRenderers[i] = gates[i].GetComponentsInChildren<Renderer>(true);
                gateRendererStates[i] = new bool[gateRenderers[i].Length];
                gatePropertyBlocks[i] = new MaterialPropertyBlock[gateRenderers[i].Length];
                for (int r = 0; r < gateRenderers[i].Length; r++)
                {
                    gateRendererStates[i][r] = gateRenderers[i][r].enabled;
                    gatePropertyBlocks[i][r] = new MaterialPropertyBlock();
                    gateRenderers[i][r].GetPropertyBlock(gatePropertyBlocks[i][r]);
                }
            }

        }

        IEnumerator EnterForest()
        {
            player.CanControl = false;
            lobbyVeil = 1;
            yield return null;
            for (float t = 0; t < 1.9f; t += Time.deltaTime)
            {
                lobbyVeil = 1 - Mathf.SmoothStep(0, 1, t / 1.9f);
                yield return null;
            }
            lobbyVeil = 0;
            player.CanControl = true;
        }

        void Update()
        {
            holdingRelease = false;
            guideMoving = false;
            if (!player || !player.viewCamera || player.SoundMenuOpen || crossing || lobbyVeil > 0) return;
            if (player.PointerLocked && player.CanControl && !IsReleasingGuardian && !IsIntroducingGuardian
                && !(ActiveCourse && ActiveCourse.IsRespawning))
            {
                focused = FindFocus();
                if (CanReleaseGuardian(focused))
                {
                    holdingRelease = InteractHeld();
                    holdProgress = holdingRelease ? Mathf.Min(guardianHoldSeconds, holdProgress + Time.deltaTime)
                        : Mathf.Max(0f, holdProgress - Time.deltaTime * 2f);
                    if (holdingRelease && holdProgress >= guardianHoldSeconds) StartCoroutine(ReleaseSequence(focused));
                }
                else
                {
                    holdProgress = 0f;
                    if (focused && (CanTalk
                        ? player.PointerLockFrame != Time.frameCount && GuardianEncounter.AdvancePressed()
                        : InteractPressed())) Interact(focused);
                }
            }
            else { focused = null; holdProgress = 0f; }
            UpdateGuide();
        }

        void LateUpdate()
        {
            if (!player || !player.isActiveAndEnabled)
            {
                StopFocusAudio();
                StopGuideAudio();
                return;
            }
            UpdateGuideAudio();
            var actor = IsReleasingGuardian && Stage < actors.Length ? actors[Stage] : null;
            var passage = actor ? actor.passage : null;
            // The guardian walks and pushes before the passage actually moves.
            float opening = passage && passage.IsOpening ? passage.OpenAmount : 0f;
            float held = HeldAmount;
            float rise = ActiveEncounter ? ActiveEncounter.RiseProgress : 0f;
            player.ApplyReleaseFeedback(held, opening, rise);
            if (held > 0f && player.viewCamera)
            {
                if (!focusPlayingId.HasValue && AkSoundEngine.IsInitialized())
                    focusPlayingId = AkSoundEngine.PostEvent(GuardianFocusEvent, player.viewCamera.gameObject);
            }
            else StopFocusAudio();
        }

        void StopFocusAudio()
        {
            if (focusPlayingId is uint id && id != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(id, 80);
            focusPlayingId = null;
        }

        void UpdateGuideAudio()
        {
            if (!GuideSummoned || crossing || !wisp || !wisp.gameObject.activeInHierarchy
                || (ActiveEncounter && ActiveEncounter.IsPresentingGuide) || !AkSoundEngine.IsInitialized())
            {
                StopGuideAudio();
                return;
            }

            bool starting = guidePlayingId == AkSoundEngine.AK_INVALID_PLAYING_ID;
            if (!starting && guideMoving == sentGuideMoving) return;

            var emitter = wisp.gameObject;
            if (starting)
            {
                if (!emitter.TryGetComponent<AkGameObj>(out _)) emitter.AddComponent<AkGameObj>();
                AkSoundEngine.SetObjectPosition(emitter, wisp);
            }

            // Set the initial switch before playback, then let the same loop follow the guide.
            string state = guideMoving ? "Movimiento" : "IDLE";
            if (AkSoundEngine.SetSwitch(GuideSwitchGroup, state, emitter) != AKRESULT.AK_Success) return;
            if (starting)
                guidePlayingId = AkSoundEngine.PostEvent(GuideFlightEvent, emitter);

            sentGuideMoving = guideMoving;
        }

        void StopGuideAudio()
        {
            if (guidePlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(guidePlayingId, 80);
            guidePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void OnDisable()
        {
            holdingRelease = false;
            holdProgress = 0f;
            StopFocusAudio();
            StopGuideAudio();
            if (player) player.ClearReleaseFeedback();
        }

        GuardianInteractable FindFocus()
        {
            var cameraTransform = player.viewCamera.transform;
            var hits = Physics.SphereCastAll(cameraTransform.position, 0.11f, cameraTransform.forward,
                interactionDistance, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (!hit.collider || hit.collider.transform.IsChildOf(player.transform)) continue;
                var candidate = hit.collider.GetComponentInParent<GuardianInteractable>();
                // The first solid object occludes objects behind it.
                if (candidate && candidate.kind == InteractionKind.Trial && ActiveTrial && ActiveEncounter.IsReady
                    && string.IsNullOrEmpty(ActiveTrial.Prompt(candidate))) return null;
                return candidate && !candidate.Resolved ? candidate : null;
            }
            return null;
        }

        void Interact(GuardianInteractable item)
        {
            if (!item || item.Resolved || IsReleasingGuardian || IsIntroducingGuardian) return;
            if (item.kind == InteractionKind.Exit)
            {
                if (finalPortal && finalPortal.exit == item && finalPortal.CanFinish(this)) StartCoroutine(CrossPortal());
                else Notify(finalPortal ? finalPortal.ExitPrompt(this) : "Primero liberá a los tres guardianes.");
                return;
            }
            if (item.stage != Stage)
            {
                Notify(item.stage > Stage ? "La luz te espera en el santuario anterior." : "Este santuario ya descansa.");
                return;
            }
            if (item.kind == InteractionKind.Guardian && ActiveEncounter && !ActiveEncounter.IsReady)
            { ActiveEncounter.Begin(); return; }
            if (item.kind == InteractionKind.Trial)
            {
                if (ActiveTrial && ActiveEncounter.IsReady && ActiveTrial.IsActive) ActiveTrial.TryInteract(item);
                return;
            }
            if (item.kind != InteractionKind.Guardian && ActiveCourse && !ActiveCourse.CanCollect(item))
            { Notify("Esta luz está sobre la piedra."); return; }
            switch (item.kind)
            {
                case InteractionKind.Memory:
                    if (Stage == 0 && item.TryGetComponent<GuardianOrbVisual>(out var orb))
                    {
                        orb.PlayPickupBurst();
                        if (AkSoundEngine.IsInitialized())
                            AkSoundEngine.PostEvent(ParticlePickupEvent, item.gameObject);
                    }
                    item.SetResolved(true);
                    MemoryCount++;
                    if (ActiveCourse) ActiveCourse.RefreshCompletion();
                    Notify("Brasa recuperada · " + MemoryCount + " / 3", 2.5f);
                    break;
                case InteractionKind.Sequence:
                    if (item.order == SequenceCount)
                    {
                        item.SetResolved(true);
                        SequenceCount++;
                        if (ActiveCourse) ActiveCourse.RefreshCompletion();
                        Notify("Sello " + SequenceCount + " / 3", 2.5f);
                    }
                    else
                    {
                        SequenceCount = 0;
                        foreach (var seal in interactions)
                            if (seal && seal.kind == InteractionKind.Sequence) seal.SetResolved(false);
                        if (ActiveCourse) ActiveCourse.RetryCourse();
                        else ReturnGuideToFirstSeal();
                        Notify("Los ecos perdieron su orden.", 5f);
                    }
                    break;
                case InteractionKind.Ward:
                    item.SetResolved(true);
                    SetTrialProgress(2, WardCount + 1);
                    if (ActiveCourse) ActiveCourse.RefreshCompletion();
                    Notify("Farol " + WardCount + " / 3", 2.5f);
                    break;
                case InteractionKind.Guardian:
                    if (Stage == 0 && MemoryCount < 3) Notify("Faltan brasas.");
                    else if (!TrialSatisfied) Notify(Stage == 1 ? "La memoria sigue incompleta." : Stage == 2 ? "La llama todavía no llegó al altar." : "Todavía falta una luz.");
                    else if (Stage == 1 && SequenceCount < 3) Notify("Faltan ecos.");
                    else if (Stage == 2 && WardCount < 3) Notify("Falta encender el altar.");
                    else Notify("Mantené E para liberar al guardián.");
                    break;
            }
        }

        bool CanReleaseGuardian(GuardianInteractable guardian)
        {
            if (!guardian || guardian.kind != InteractionKind.Guardian || guardian.Resolved || guardian.stage != Stage)
                return false;
            if (IsReleasingGuardian || IsIntroducingGuardian || (ActiveEncounter && !ActiveEncounter.IsReady) || !TrialSatisfied)
                return false;
            return (Stage == 0 && MemoryCount >= 3) || (Stage == 1 && SequenceCount >= 3) || (Stage == 2 && WardCount >= 3);
        }

        IEnumerator ReleaseSequence(GuardianInteractable guardian)
        {
            IsReleasingGuardian = true;
            holdProgress = 0;
            focused = null;
            int releasedStage = guardian.stage;
            if (releasedStage == 2) CueElianRelease();
            var actor = releasedStage < actors.Length ? actors[releasedStage] : null;
            bool gateMoment = false;
            Action openPassage = () =>
            {
                if (gateMoment) return;
                gateMoment = true;
                if ((!actor || !actor.passage) && releasedStage < gates.Length && gates[releasedStage]) StartCoroutine(OpenGate(releasedStage));
            };
            Notify(releasedStage == 0 ? "Aren · «Bajo la tierra, Nara vuelve a cantar.»"
                : releasedStage == 1 ? "Nara · «Las raíces se apartan. Elian, ¿oís nuestro canto?»"
                : "Elian · «Ahora lo recuerdo… El alba tenía el color de esta llama.»", 12f);
            if (releasedStage < encounters.Length && encounters[releasedStage])
                yield return encounters[releasedStage].RetireTrialRoutine();
            if (actor) yield return actor.ReleaseRoutine(openPassage);
            else { openPassage(); yield return new WaitForSeconds(1.3f); }
            if (!gateMoment) openPassage();
            guardian.SetResolved(true);
            FreedCount++;
            Stage = FreedCount;
            InvalidateGuideNavigation();
            IsReleasingGuardian = false;
            Notify(FreedCount == 3 ? "El Umbral está abierto." : FreedCount == 1 ? "La cripta está abierta." : "El santuario está abierto.", 4f);
        }

        IEnumerator OpenGate(int index)
        {
            var gate = gates[index];
            // The seal dissolves in its frame; it never rises through the ceiling.
            var renderers = gateRenderers[index];
            var block = new MaterialPropertyBlock();
            float elapsed = 0f;
            const float duration = 1.2f;
            while (elapsed < duration && gate)
            {
                elapsed += Time.deltaTime;
                float remaining = 1f - Mathf.SmoothStep(0f, 1f, elapsed / duration);
                foreach (var renderer in renderers)
                {
                    if (!renderer || !renderer.sharedMaterial) continue;
                    renderer.GetPropertyBlock(block);
                    var material = renderer.sharedMaterial;
                    foreach (string property in gateColorProperties)
                        if (material.HasProperty(property))
                        { Color color = material.GetColor(property); color.a *= remaining; block.SetColor(property, color); }
                    if (material.HasProperty("_EmissiveColor")) block.SetColor("_EmissiveColor", material.GetColor("_EmissiveColor") * remaining);
                    renderer.SetPropertyBlock(block);
                }
                yield return null;
            }
            if (gateColliders[index] != null)
                foreach (var collider in gateColliders[index]) if (collider) collider.enabled = false;
            if (gate) gate.SetActive(false);
        }

        void UpdateGuide()
        {
            if (!wisp || !player || !GuideSummoned) return;
            if (ActiveEncounter && ActiveEncounter.IsPresentingGuide) return;
            if (ActiveEncounter && !ActiveEncounter.IsReady)
            {
                var approach = ActiveEncounter.ApproachTarget(player.transform.position);
                if (approach)
                {
                    Vector3 approachDestination = GuideDestination(approach);
                    bool catchUp = Vector3.Dot(approachDestination - wispBase, player.transform.position - wispBase) > 0;
                    if (Vector3.Distance(player.transform.position, wispBase) < guideWaitDistance || catchUp)
                        MoveGuideToward(approachDestination);
                }
                AnimateGuide(); return;
            }
            if (ActiveTrial)
            {
                Transform trialTarget = ActiveTrial.GuideTarget;
                if (ActiveTrial.IsComplete && ActiveEncounter.guardian) trialTarget = ActiveEncounter.guardian.transform;
                if (trialTarget)
                {
                    bool jumpingWithFlame = ActiveTrial is GuardianFlameTrial flame && flame.parkour
                        && flame.IsCarrying && flame.parkour.HasStarted && !flame.IsComplete;
                    Vector3 trialDestination = jumpingWithFlame ? trialTarget.position : GuideDestination(trialTarget);
                    bool trialCatchingUp = Vector3.Dot(trialDestination - wispBase, player.transform.position - wispBase) > 0;
                    if (Vector3.Distance(player.transform.position,wispBase) < guideWaitDistance || trialCatchingUp)
                        MoveGuideToward(trialDestination);
                }
                AnimateGuide(); return;
            }
            var course = ActiveCourse;
            if (course)
            {
                Vector3 courseDestination;
                bool hasCourseTarget = course.TryGetGuidePosition(out courseDestination);
                if (!hasCourseTarget && course.IsComplete)
                {
                    foreach (var item in interactions)
                        if (item && item.kind == InteractionKind.Guardian && item.stage == Stage)
                        { courseDestination = item.transform.position + Vector3.up * .8f; hasCourseTarget = true; break; }
                }
                if (hasCourseTarget)
                {
                    bool catchUp = Vector3.Dot(courseDestination - wispBase, player.transform.position - wispBase) > 0;
                    if (Vector3.Distance(player.transform.position, wispBase) < guideWaitDistance || catchUp)
                        MoveGuideToward(courseDestination);
                    AnimateGuide();
                    return;
                }
            }
            Transform target = null;
            if (guidePoints != null && guidePoints.Length > 0)
            {
                if (guideStage != Stage)
                {
                    guideStage = Stage;
                    guideIndex = FirstPointForStage(Stage);
                    InvalidateGuideNavigation();
                }
                if (guideIndex >= 0 && guideIndex < guidePoints.Length)
                {
                    var waypoint = guidePoints[guideIndex];
                    target = waypoint.point;
                    if (target && Vector3.Distance(player.transform.position, target.position) < 3.8f
                        && Vector3.Distance(wispBase, target.position) < 1.4f
                        && (!waypoint.waitFor || waypoint.waitFor.Resolved))
                    {
                        int next = guideIndex + 1;
                        if (next < guidePoints.Length && guidePoints[next] != null && guidePoints[next].stage == Stage)
                        {
                            guideIndex = next;
                            target = guidePoints[next].point;
                        }
                    }
                }
            }
            else if (guideRoute != null && guideRoute.Length > 0)
            {
                guideIndex = Mathf.Clamp(guideIndex, 0, guideRoute.Length - 1);
                target = guideRoute[guideIndex];
                if (target && Vector3.Distance(player.transform.position, target.position) < 3.8f
                    && guideIndex < guideRoute.Length - 1) target = guideRoute[++guideIndex];
            }
            Vector3 destination = target ? GuideDestination(target) : wispBase;
            bool catchingUp = target && Vector3.Dot(destination - wispBase, player.transform.position - wispBase) > 0f;
            if (target && (Vector3.Distance(player.transform.position, wispBase) < guideWaitDistance || catchingUp))
                MoveGuideToward(destination);
            AnimateGuide();
        }

        void AnimateGuide()
        {
            wisp.position = wispBase + Vector3.up * Mathf.Sin(Time.time * 2.1f) * .1f;
            if (wispLight) wispLight.color = Color.Lerp(guideColor, Color.white, (Mathf.Sin(Time.time * 2f) + 1f) * .06f);
        }

        Vector3 GuideDestination(Transform target)
        {
            if (!useNavigation) return target.position;
            // Reuse one path; the guide and its waypoints hover above the baked walking surface.
            if (guidePath == null) guidePath = new NavMeshPath();
            if (navigationTarget != target || (navigationTargetPosition - target.position).sqrMagnitude > .04f
                || Time.time >= nextGuideRepath)
            {
                navigationTarget = target;
                navigationTargetPosition = target.position;
                nextGuideRepath = Time.time + Mathf.Max(.1f, guideRepathInterval);
                guideHasPath = false;
                guideCornerIndex = 0;
                Vector3 hover = Vector3.up * guideHoverHeight;
                if (NavMesh.SamplePosition(wispBase - hover, out var from, 3f, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(target.position - hover, out var to, 3f, NavMesh.AllAreas)
                    && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, guidePath)
                    && guidePath.status == NavMeshPathStatus.PathComplete)
                {
                    guideCorners = guidePath.corners;
                    guideHasPath = guideCorners.Length > 0;
                    // Reach the sampled start before turning when the guide is off the mesh.
                    while (guideCornerIndex < guideCorners.Length - 1
                        && Vector3.Distance(wispBase, guideCorners[guideCornerIndex] + hover) < .35f)
                        guideCornerIndex++;
                }
                else guideCorners = Array.Empty<Vector3>();
            }
            if (!guideHasPath) return target.position;
            Vector3 offset = Vector3.up * guideHoverHeight;
            while (guideCornerIndex < guideCorners.Length - 1
                && Vector3.Distance(wispBase, guideCorners[guideCornerIndex] + offset) < .25f)
                guideCornerIndex++;
            return guideCorners[guideCornerIndex] + offset;
        }

        void MoveGuideToward(Vector3 destination)
        {
            float maxTravel = guideSpeed * Time.deltaTime;
            Vector3 proposed = Vector3.MoveTowards(wispBase, destination, maxTravel);
            Vector3 delta = proposed - wispBase;
            if (delta.sqrMagnitude > .0001f)
            {
                // Gates are excluded from the bake, but still stop the guide until they open.
                // The same guard keeps the direct fallback from crossing scenery without a path.
                foreach (var hit in Physics.RaycastAll(wispBase, delta.normalized, delta.magnitude + .08f,
                    ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.collider.transform.IsChildOf(player.transform)
                        && !hit.collider.transform.IsChildOf(wisp)
                        && !hit.collider.GetComponentInParent<GuardianInteractable>()) return;
                }
            }
            // Only route travel counts. AnimateGuide also bobs while idle.
            guideMoving = proposed != wispBase;
            wispBase = proposed;
        }

        void InvalidateGuideNavigation()
        {
            navigationTarget = null;
            nextGuideRepath = 0f;
            guideHasPath = false;
            guideCornerIndex = 0;
            guideCorners = Array.Empty<Vector3>();
            if (guidePath != null) guidePath.ClearCorners();
        }

        int FirstPointForStage(int stage)
        {
            for (int i = 0; i < guidePoints.Length; i++)
                if (guidePoints[i] != null && guidePoints[i].point && guidePoints[i].stage == stage) return i;
            return -1;
        }

        void ReturnGuideToFirstSeal()
        {
            InvalidateGuideNavigation();
            if (guidePoints == null) return;
            for (int i = 0; i < guidePoints.Length; i++)
                if (guidePoints[i] != null && guidePoints[i].point && guidePoints[i].stage == 1
                    && guidePoints[i].waitFor && guidePoints[i].waitFor.kind == InteractionKind.Sequence
                    && guidePoints[i].waitFor.order == 0)
                { guideIndex = i; return; }
            guideIndex = FirstPointForStage(1);
        }

        public void SetTrialProgress(int stage, int count)
        {
            if (stage == 1) SequenceCount = Mathf.Clamp(count,0,3);
            else if (stage == 2)
            {
                int before = WardCount;
                WardCount = Mathf.Clamp(count, 0, 3);
                // Only a newly lit brazier advances the score. Relighting the torch doesn't.
                if (before < 1 && WardCount >= 1) onAltarLit.Invoke();
                if (before < 2 && WardCount >= 2) onElianFreed.Invoke();
            }
        }

        void CueElianRelease() => onPortalCrossed.Invoke();

        public void ResetPlatformTrial()
        { ResetTrial(0); }

        public void ResetTrial(int stage)
        {
            if (Stage != stage || IsReleasingGuardian) return;
            if (stage == 0) MemoryCount = 0;
            else if (stage == 1) SequenceCount = 0;
            else if (stage == 2) WardCount = 0;
            holdProgress = 0;
            focused = null;
            InteractionKind kind = stage == 0 ? InteractionKind.Memory : stage == 1 ? InteractionKind.Sequence : InteractionKind.Ward;
            foreach (var item in interactions)
                if (item && item.kind == kind && item.stage == stage) item.SetResolved(false);
        }

        public void RefreshInteractionContacts()
        {
            if (!player) return;
            var body = player.GetComponent<CharacterController>();
            if (!body) return;
            // Interaction volumes remain queryable by the camera, but cannot become extra
            // footholds or stop the player while landing on a collectible's platform.
            foreach (var item in interactions)
                if (item)
                    foreach (var collider in item.GetComponentsInChildren<Collider>(true))
                        if (collider && collider != body)
                        {
                            // The exit contact is also the solid edge of the playable world.
                            bool solidThreshold = finalPortal && collider == finalPortal.boundary;
                            Physics.IgnoreCollision(body, collider, !solidThreshold);
                        }
        }

        public void ResetCourseGuide(Vector3 position, bool moveParticles = false)
        {
            InvalidateGuideNavigation();
            guideStage = -1;
            guideMoving = false;
            if (!wisp) return;
            Vector3 offset = position - wisp.position;
            wisp.position = wispBase = position;
            foreach (var trail in wisp.GetComponentsInChildren<TrailRenderer>()) trail.Clear();
            foreach (var system in wisp.GetComponentsInChildren<ParticleSystem>())
            {
                if (!moveParticles) { system.Clear(false); continue; }
                // Local particles already follow Lumbre. Shift the world-space glow without restarting it.
                if (system.main.simulationSpace != ParticleSystemSimulationSpace.World || system.particleCount == 0) continue;
                var particles = new ParticleSystem.Particle[system.particleCount];
                int count = system.GetParticles(particles);
                for (int i = 0; i < count; i++) particles[i].position += offset;
                system.SetParticles(particles, count);
            }
        }

        public void SummonGuide(Vector3 position)
        {
            GuideSummoned = true;
            if (wisp) wisp.gameObject.SetActive(true);
            ResetCourseGuide(position);
            if (wisp) foreach (var particles in wisp.GetComponentsInChildren<ParticleSystem>()) particles.Play();
        }

        IEnumerator CrossPortal(bool previewCat = false)
        {
            if (crossing || Completed) yield break;
            if (!Application.CanStreamedLevelBeLoaded(FinaleScene) || !Application.CanStreamedLevelBeLoaded("Lobby"))
            {
                Notify("Habilitá ConcilioDelAlba y Lobby en las escenas de compilación.");
                yield break;
            }
            crossing = true;
            focused = null;
            player.CanControl = false;
            originalFov = player.viewCamera.fieldOfView;
            // The listener, the guide and any music emitter on the main level stay alive.
            var scene = SceneManager.GetSceneByName(FinaleScene);
            var loading = scene.isLoaded ? null : SceneManager.LoadSceneAsync(FinaleScene, LoadSceneMode.Additive);
            for (float t = 0; t < 1.2f; t += Time.deltaTime)
            {
                portalVeil = Mathf.SmoothStep(0, 1, t / 1.2f);
                player.viewCamera.fieldOfView = originalFov + 12 * portalVeil;
                yield return null;
            }
            portalVeil = 1;
            if (loading != null) yield return loading;
            scene = SceneManager.GetSceneByName(FinaleScene);
            if (scene.isLoaded)
                foreach (var root in scene.GetRootGameObjects())
                    if (root.TryGetComponent(out finale)) break;
            if (!finale || !finale.IsReady || !wisp)
            {
                if (scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
                player.viewCamera.fieldOfView = originalFov;
                player.CanControl = true;
                crossing = false;
                portalVeil = 0;
                finale = null;
                Notify("Revisá las referencias de Lumbre y del Concilio del Alba.");
                yield break;
            }
            while (player.SoundMenuOpen) yield return null;
            // The main scene and its portal stay loaded during the Concilio.
            if (finalPortal) finalPortal.StopPortalSound();
            portalVeil = 0;
            yield return finale.Perform(this, previewCat);
            // Keep both scenes covered until the lobby can reveal its own white curtain.
            Completed = true;
            player.enabled = false;
            yield return null;
            onJourneyReset.Invoke();
            LobbyController.ArrivingFromFinale = true;
            SceneManager.LoadSceneAsync("Lobby", LoadSceneMode.Single);
        }

#if UNITY_EDITOR
        const string RehearsalMenu = "Guardianes/Ensayar el Concilio en Play";

        [UnityEditor.MenuItem(RehearsalMenu, true)]
        static bool CanRehearseFromMenu() => Application.isPlaying && FindFirstObjectByType<GuardianLevel>();

        [UnityEditor.MenuItem(RehearsalMenu)]
        static void RehearseFromMenu()
        {
            var level = FindFirstObjectByType<GuardianLevel>();
            if (level) level.RehearseFinale();
        }

        [ContextMenu("Ensayar el Concilio en Play")]
        void RehearseFinale() => BeginRehearsal(false);

        internal void BeginRehearsal(bool previewCat)
        {
            if (!Application.isPlaying || !player || !player.CanControl
                || Completed || crossing || IsReleasingGuardian || IsIntroducingGuardian) return;
            if (Stage != 0 || (ActiveEncounter && ActiveEncounter.IsReady))
            {
                Notify("Para ensayar el final, usá esta opción al comenzar, antes de hablar con Aren.");
                return;
            }
            if (player.SoundMenuOpen) player.CloseSoundMenu();
            onAltarLit.Invoke();
            onElianFreed.Invoke();
            CueElianRelease();
            StartCoroutine(CrossPortal(previewCat));
        }
#endif

        public void RestartJourney()
        {
            if (crossing) return;
            StopGuideAudio();
            guideMoving = false;
            StopAllCoroutines();
            onJourneyReset.Invoke();
            if (finale)
            {
                player.viewCamera.fieldOfView = originalFov;
                SceneManager.UnloadSceneAsync(finale.gameObject.scene);
                finale = null;
            }
            noticeUntil = lobbyVeil = 0;
            Stage = FreedCount = MemoryCount = SequenceCount = WardCount = 0;
            Completed = false;
            IsReleasingGuardian = false;
            holdProgress = 0f;
            focused = null;
            guideStage = -1;
            guideIndex = 0;
            InvalidateGuideNavigation();
            foreach (var item in interactions) if (item) item.SetResolved(false);
            foreach (var actor in actors) if (actor) actor.ResetCaptivity();
            foreach (var encounter in encounters) if (encounter) encounter.ResetEncounter();
            if (encounters.Length == 0 && platformCourse) platformCourse.ResetCourse();
            for (int i = 0; i < gates.Length; i++)
            {
                if (!gates[i]) continue;
                gates[i].transform.position = gatePositions[i];
                gates[i].SetActive(gateActiveStates[i]);
                for (int c = 0; c < gateColliders[i].Length; c++)
                    if (gateColliders[i][c]) gateColliders[i][c].enabled = gateColliderStates[i][c];
                for (int r = 0; r < gateRenderers[i].Length; r++)
                    if (gateRenderers[i][r])
                    {
                        gateRenderers[i][r].enabled = gateRendererStates[i][r];
                        gateRenderers[i][r].SetPropertyBlock(gatePropertyBlocks[i][r]);
                    }
            }
            for (int i = 0; i < guardianVisuals.Length; i++)
                if (guardianVisuals[i]) guardianVisuals[i].localPosition = guardianPositions[i];
            if (wisp)
            {
                wisp.position = wispBase = wispHome;
                foreach (var trail in wisp.GetComponentsInChildren<TrailRenderer>()) trail.Clear();
                foreach (var particles in wisp.GetComponentsInChildren<ParticleSystem>()) particles.Clear();
                GuideSummoned = encounters.Length == 0;
                wisp.gameObject.SetActive(GuideSummoned);
            }
            if (player)
            {
                player.ResetToSpawn();
                RefreshInteractionContacts();
                player.CanControl = true;
                player.SetPointerLock(true);
            }

        }

        void Notify(string message, float seconds = 4f) { notice = message; noticeUntil = Time.time + seconds; }
        public void ShowNotice(string message, float seconds = 4f) => Notify(message, seconds);

        static bool InteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        static bool InteractHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.eKey.isPressed;
#else
            return Input.GetKey(KeyCode.E);
#endif
        }

        string Objective()
        {
            if (IsReleasingGuardian || IsIntroducingGuardian) return "";
            if (ActiveEncounter && !ActiveEncounter.IsReady)
                return Stage == 0 ? "Hablar con Aren." : Stage == 1 ? "Hablar con Nara." : "Hablar con Elian.";
            if (ActiveTrial) return ActiveTrial.IsComplete ? (Stage == 1 ? "Liberar a Nara." : "Liberar a Elian.") : ActiveTrial.Objective;
            if (Stage == 0) return MemoryCount < 3 ? "Recuperar las tres brasas." : "Liberar a Aren.";
            if (Stage == 1) return SequenceCount < 3 ? "Recuperar los ecos: I → II → III." : "Liberar a Nara.";
            if (Stage == 2) return WardCount < 3 ? "Encender los braseros y el altar." : "Liberar a Elian.";
            return "Cruzar el umbral con Lumbre · E.";
        }

        bool CanTalk => focused && focused.kind == InteractionKind.Guardian && focused.stage == Stage
            && ActiveEncounter && !ActiveEncounter.IsReady;

        string Prompt()
        {
            if (!focused) return "";
            if (focused.kind == InteractionKind.Exit) return finalPortal ? finalPortal.ExitPrompt(this) : "Acercate al portal";
            if (focused.stage != Stage) return "Este guardián todavía no puede ser liberado";
            if (CanTalk) return "E / CLIC  ·  Hablar con el guardián";
            if (focused.kind == InteractionKind.Trial) return ActiveTrial && ActiveEncounter.IsReady ? ActiveTrial.Prompt(focused) : "Hablar primero con el guardián";
            if (ActiveTrial && !ActiveTrial.IsComplete && focused.kind == InteractionKind.Guardian) return Stage == 1 ? "Recuperar los recuerdos" : "Llevar la llama al altar";
            if (focused.kind == InteractionKind.Memory) return "Recuperar brasa";
            if (focused.kind == InteractionKind.Sequence) return "Encender " + focused.displayName;
            if (focused.kind == InteractionKind.Ward) return "Encender brasero de refugio";
            if (Stage == 0 && MemoryCount < 3) return "Brasas · " + MemoryCount + " / 3";
            if (ActiveCourse && !ActiveCourse.IsComplete) return "Faltan luces por recuperar";
            if (Stage == 1 && SequenceCount < 3) return "Ecos · " + SequenceCount + " / 3";
            if (Stage == 2 && WardCount < 3) return "Braseros · " + WardCount + " / 3";
            return "Mantener E · liberar al guardián";
        }

        void OnGUI()
        {
            if (player && player.SoundMenuOpen) return;
            // This HUD has no IMGUI input controls. Rendering only on Repaint avoids
            // repeating font measurements and atlas draws during layout/input passes.
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            if (ui == null) ui = new GuardianUiTheme();
            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            Color previousContentColor = GUI.contentColor;
            int previousDepth = GUI.depth;
            try
            {
                float scale = Mathf.Max(.1f, Mathf.Min(Screen.width / 1600f, Screen.height / 900f));
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                GUI.color = GUI.contentColor = Color.white;
                GUI.depth = 0;
                float width = Screen.width / scale;
                float height = Screen.height / scale;
                if (lobbyVeil > 0)
                {
                    GuardianUiTheme.Fill(new Rect(0, 0, width, height), new Color(5/255f, 8/255f, 6/255f, lobbyVeil));
                    GUI.color = new Color(1, 1, 1, Mathf.Sin(lobbyVeil * Mathf.PI));
                    ui.Label(new Rect(0, height * .49f - 36, width, 62), "Bosque de las brasas", ui.CenterTitle);
                    ui.Divider(new Rect(width / 2 - 180, height * .49f + 33, 360, 36));
                    return;
                }
                if (crossing)
                {
                    if (portalVeil > 0)
                        GuardianFinale.DrawLight(width, height, portalVeil);
                    else if (finale) finale.Draw(ui, width, height);
                    return;
                }

                DrawJourneyHeader(width);
                bool dialogueVisible = ActiveEncounter && ActiveEncounter.CurrentDialogue != null;
                if (ActiveTrial is GuardianFlameTrial flame && flame.IsActive && !flame.IsComplete && !IsIntroducingGuardian)
                    DrawFlameStatus(width, flame);

                if (!dialogueVisible)
                {
                    DrawJourneyFooter(width, height);
                    if (player && player.PointerLocked && !IsIntroducingGuardian)
                    {
                        DrawReticle(width * .5f, height * .5f, focused);
                        if (focused) DrawInteraction(width, height);
                    }
                    else if (player && player.CanControl)
                        DrawCursorPrompt(width, height);

                    if (Time.time < noticeUntil && !string.IsNullOrEmpty(notice))
                        DrawNotice(width);
                }
                else DrawGuardianDialogue(width, height);
            }
            finally
            {
                GUI.matrix = previousMatrix;
                GUI.color = previousColor;
                GUI.contentColor = previousContentColor;
                GUI.depth = previousDepth;
            }
        }

        void DrawJourneyHeader(float width)
        {
            ui.Image(GuardianUiTheme.Art.Branch, new Rect(34, 29, 34, 64), Color.white);
            ui.Label(new Rect(84, 29, 550, 43), "GUARDIANES DEL UMBRAL", ui.Heading);
            string areaName = weather ? weather.CurrentAreaName.ToUpperInvariant() : uiAreaNames[Mathf.Clamp(Stage, 0, 3)];
            ui.Label(new Rect(85, 75, 540, 31), areaName, ui.Small);
            ui.Divider(new Rect(82, 103, 380, 38), .68f);

            float left = width - 270;
            ui.Label(new Rect(left, 30, 234, 32), FreedCount + " / 3  LIBERADOS", ui.CenterSmall);
            for (int i = 0; i < 3; i++)
            {
                float alpha = i < FreedCount ? 1f : i == Stage ? .85f : .34f;
                Rect medal = new Rect(left + 19 + i * 75, 73, 46, 46);
                Color tint = new Color(1, 1, 1, alpha);
                ui.Image(GuardianUiTheme.Art.Medallion, medal, tint);
                ui.Image(GuardianArt(i), new Rect(medal.x + 13, medal.y + 9, 20, 28), tint);
            }
        }

        static GuardianUiTheme.Art GuardianArt(int stage)
        {
            return stage == 0 ? GuardianUiTheme.Art.Flame
                : stage == 1 ? GuardianUiTheme.Art.Branch : GuardianUiTheme.Art.Lantern;
        }

        void DrawJourneyFooter(float width, float height)
        {
            string objective = Objective();
            if (!string.IsNullOrEmpty(objective))
            {
                const float textWidth = 455;
                float bodyHeight = Mathf.Max(30, ui.TextHeight(objective, ui.Body, textWidth));
                float top = height - 129 - bodyHeight;
                ui.Image(GuardianUiTheme.Art.Branch, new Rect(35, top + 2, 28, 54), new Color(1, 1, 1, .8f));
                ui.Label(new Rect(80, top, textWidth, 28), "OBJETIVO", ui.Eyebrow);
                ui.Label(new Rect(80, top + 33, textWidth, bodyHeight), objective, ui.Body);
                ui.Divider(new Rect(78, top + bodyHeight + 39, 320, 28), .7f);
            }
            string progress = CanReleaseGuardian(focused) ? "Sostené E durante " + guardianHoldSeconds.ToString("0.#") + " segundos"
                : ActiveTrial ? ActiveTrial.ProgressLabel : Stage == 0 ? "Brasas  " + MemoryCount + " / 3"
                : Stage == 1 ? "Sellos  " + SequenceCount + " / 3"
                : Stage == 2 ? "Braseros  " + WardCount + " / 3"
                : "Un último paso hacia el amanecer";
            ui.Label(new Rect(35, height - 61, 620, 25), "WASD  mover     ESPACIO  saltar     SHIFT  correr", ui.Small);
            ui.Label(new Rect(35, height - 35, 620, 25), "MOUSE  mirar     E  interactuar     ESC  pausa y sonido", ui.Small);
            ui.Divider(new Rect(width - 321, height - 106, 285, 28), .6f);
            ui.Label(new Rect(width - 456, height - 75, 420, 51), progress, ui.RightSmall);
        }

        void DrawFlameStatus(float width, GuardianFlameTrial flame)
        {
            Rect panel = new Rect(width - 338, 155, 302, 143);
            ui.Panel(panel, .86f);
            ui.Image(GuardianUiTheme.Art.Flame, new Rect(panel.x + 29, panel.y + 36, 25, 49), Color.white);
            string exposure = flame.IsSheltered ? "A CUBIERTO" : "BAJO LA LLUVIA";
            Color flameTint = flame.IsSheltered ? GuardianUiTheme.Sage : GuardianUiTheme.Ember;
            ui.Label(new Rect(panel.x + 70, panel.y + 28, 204, 29), exposure, ui.Small);
            ui.Label(new Rect(panel.x + 70, panel.y + 60, 204, 32),
                flame.IsCarrying ? "Llama · " + Mathf.CeilToInt(flame.Charge * 100) + "%" : "Antorcha apagada", ui.Body);
            ui.Bar(new Rect(panel.x + 70, panel.y + 108, 195, 4), flame.IsCarrying ? flame.Charge : 0, flameTint);
        }

        static void DrawReticle(float x, float y, bool hasFocus)
        {
            Color color = hasFocus ? GuardianUiTheme.Gold : new Color(1, 1, 1, .7f);
            GuardianUiTheme.Fill(new Rect(x - 1, y - 1, 2, 2), color);
            if (!hasFocus) return;
            GuardianUiTheme.Fill(new Rect(x - 6, y - 1, 2, 2), color);
            GuardianUiTheme.Fill(new Rect(x + 4, y - 1, 2, 2), color);
            GuardianUiTheme.Fill(new Rect(x - 1, y - 6, 2, 2), color);
            GuardianUiTheme.Fill(new Rect(x - 1, y + 4, 2, 2), color);
        }

        Vector2 ReleaseKeyOffset()
        {
            float amount = HeldAmount;
            if (amount <= 0f) return Vector2.zero;
            float strength = Mathf.Lerp(1.2f, 3.6f, amount);
            return new Vector2(Mathf.Sin(Time.time * 59f), .7f * Mathf.Sin(Time.time * 83f)) * strength;
        }

        void DrawInteraction(float width, float height)
        {
            bool showInteractionKey = !CanTalk && (focused.kind != InteractionKind.Trial || !ActiveTrial || ActiveTrial.ShowsInteractionKey(focused));
            const float boxWidth = 620;
            float textOffset = showInteractionKey ? 96 : 34;
            float textWidth = boxWidth - textOffset - 34;
            string prompt = Prompt();
            float promptHeight = Mathf.Max(30, ui.TextHeight(prompt, ui.Body, textWidth));
            float nameHeight = Mathf.Max(24, ui.TextHeight(focused.displayName, ui.Small, textWidth));
            Rect box = new Rect((width - boxWidth) * .5f, height * .65f,
                boxWidth, Mathf.Max(116, promptHeight + nameHeight + 57));
            ui.Panel(box, .9f);
            if (showInteractionKey)
            {
                var key = new Rect(box.x + 28, box.y + 30, 47, 47);
                key.position += ReleaseKeyOffset();
                ui.Keycap(key, "E");
            }
            ui.Label(new Rect(box.x + textOffset, box.y + 24, textWidth, promptHeight), prompt, ui.Body);
            ui.Label(new Rect(box.x + textOffset, box.y + 28 + promptHeight, textWidth, nameHeight), focused.displayName, ui.Small);
            if (holdProgress > 0)
                ui.Bar(new Rect(box.x + 35, box.yMax - 23, box.width - 70, 3),
                    holdProgress / Mathf.Max(.01f, guardianHoldSeconds), GuardianUiTheme.Gold);
        }

        void DrawCursorPrompt(float width, float height)
        {
            Rect panel = new Rect((width - 590) * .5f, height * .42f, 590, 190);
            ui.Panel(panel);
            ui.Label(new Rect(panel.x + 35, panel.y + 35, 520, 45), "EL CAMINO TE ESPERA", ui.CenterHeading);
            ui.Label(new Rect(panel.x + 35, panel.y + 91, 520, 42), "Hacé clic para volver a mirar y caminar.", ui.CenterBody);
            ui.Divider(new Rect(panel.center.x - 130, panel.y + 137, 260, 27));
        }

        void DrawNotice(float width)
        {
            float noticeWidth = Mathf.Min(720, width - 100);
            float textHeight = Mathf.Max(30, ui.TextHeight(notice, ui.Body, noticeWidth - 80));
            Rect panel = new Rect((width - noticeWidth) * .5f, 158, noticeWidth, textHeight + 55);
            Color previous = GUI.color;
            GUI.color = new Color(1, 1, 1, Mathf.Clamp01((noticeUntil - Time.time) / .35f));
            ui.Panel(panel, .88f);
            ui.Label(new Rect(panel.x + 40, panel.y + 26, panel.width - 80, textHeight), notice, ui.CenterBody);
            GUI.color = previous;
        }

        void DrawGuardianDialogue(float width, float height)
        {
            float dialogueWidth = Mathf.Min(1000, width - 160);
            float innerWidth = dialogueWidth - 80;
            string dialogue = ActiveEncounter.CurrentDialogue;
            float bodyHeight = Mathf.Max(76, ui.TextHeight(dialogue, ui.Body, innerWidth));
            float panelHeight = bodyHeight + 187;
            Rect panel = new Rect((width - dialogueWidth) * .5f, height - panelHeight - 40, dialogueWidth, panelHeight);
            ui.Panel(panel, .96f);
            string speaker = Stage == 0 ? "AREN · LA ÚLTIMA BRASA" : Stage == 1 ? "NARA · LA MEMORIA DE LA PIEDRA" : "ELIAN · LA PROMESA DEL ALBA";
            ui.Label(new Rect(panel.x + 40, panel.y + 30, innerWidth, 42), speaker, ui.Heading);
            GuardianUiTheme.Fill(new Rect(panel.x + 40, panel.y + 83, innerWidth, 1), new Color(.86f, .69f, .4f, .36f));
            ui.Label(new Rect(panel.x + 40, panel.y + 101, innerWidth, bodyHeight), dialogue, ui.Body);
            float footer = panel.y + 122 + bodyHeight;
            ui.Bar(new Rect(panel.x + 40, footer - 9, innerWidth, 2), ActiveEncounter.DialogueProgress, GuardianUiTheme.Gold);
            string advance = ActiveEncounter.CanAdvanceDialogue ? "E / CLIC  ·  continuar" : "Escuchando al guardián…";
            ui.Label(new Rect(panel.x + 40, footer + 5, innerWidth - 115, 30), advance, ui.Small);
            ui.Label(new Rect(panel.xMax - 140, footer + 5, 100, 30),
                (ActiveEncounter.DialogueIndex + 1) + " / " + ActiveEncounter.dialogueLines.Length, ui.RightSmall);
        }
    }
}
