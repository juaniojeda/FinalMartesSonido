using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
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
        public float guardianHoldSeconds = 3f;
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
        string notice;
        float noticeUntil;
        int guideIndex;
        int guideStage = -1;
        Vector3 wispBase;
        Vector3 wispHome;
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
        GUIStyle smallStyle, bodyStyle, headingStyle, titleStyle, keyStyle;
        readonly Color cyan = new Color(0.35f, 0.92f, 0.91f);
        readonly Color gold = new Color(0.98f, 0.72f, 0.37f);
        readonly Color white = new Color(0.94f, 0.95f, 0.92f);

        void Start()
        {
            if (!player) player = FindFirstObjectByType<GuardianPlayer>();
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

        void Update()
        {
            if (!player || !player.viewCamera) return;
            if (Completed)
            {
                if (RestartPressed()) RestartJourney();
                return;
            }
            if (player.PointerLocked && player.CanControl && !IsReleasingGuardian && !IsIntroducingGuardian
                && !(ActiveCourse && ActiveCourse.IsRespawning))
            {
                focused = FindFocus();
                if (focused && focused.kind == InteractionKind.Guardian && focused.stage == 2 && Stage == 2 && WardCount >= 3
                    && TrialSatisfied && (!ActiveEncounter || ActiveEncounter.IsReady))
                {
                    holdProgress = InteractHeld() ? Mathf.Min(guardianHoldSeconds, holdProgress + Time.deltaTime)
                        : Mathf.Max(0f, holdProgress - Time.deltaTime * 2f);
                    if (holdProgress >= guardianHoldSeconds) ReleaseGuardian(focused);
                }
                else
                {
                    holdProgress = 0f;
                    if (focused && InteractPressed()) Interact(focused);
                }
            }
            else { focused = null; holdProgress = 0f; }
            UpdateGuide();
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
                if (finalPortal && finalPortal.exit == item && finalPortal.CanFinish(this)) CompleteJourney();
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
                    WardCount++;
                    if (ActiveCourse) ActiveCourse.RefreshCompletion();
                    Notify("Farol " + WardCount + " / 3", 2.5f);
                    break;
                case InteractionKind.Guardian:
                    if (Stage == 0 && MemoryCount < 3) Notify("Faltan brasas.");
                    else if (!TrialSatisfied) Notify(Stage == 1 ? "La memoria sigue incompleta." : Stage == 2 ? "La llama todavía no llegó al altar." : "Todavía falta una luz.");
                    else if (Stage == 1 && SequenceCount < 3) Notify("Faltan ecos.");
                    else if (Stage == 2 && WardCount < 3) Notify("Falta encender el altar.");
                    else if (Stage == 2) Notify("Mantené E para liberar al último guardián.");
                    else ReleaseGuardian(item);
                    break;
            }
        }

        void ReleaseGuardian(GuardianInteractable guardian)
        {
            if (!guardian || guardian.Resolved || guardian.stage != Stage || IsReleasingGuardian) return;
            if (IsIntroducingGuardian || (ActiveEncounter && !ActiveEncounter.IsReady) || !TrialSatisfied) return;
            if (Stage == 0 && MemoryCount < 3) return;
            if (Stage == 1 && SequenceCount < 3) return;
            if (Stage == 2 && WardCount < 3) return;
            StartCoroutine(ReleaseSequence(guardian));
        }

        IEnumerator ReleaseSequence(GuardianInteractable guardian)
        {
            IsReleasingGuardian = true;
            holdProgress = 0;
            focused = null;
            int releasedStage = guardian.stage;
            var actor = releasedStage < actors.Length ? actors[releasedStage] : null;
            bool gateMoment = false;
            Action openPassage = () =>
            {
                if (gateMoment) return;
                gateMoment = true;
                if ((!actor || !actor.passage) && releasedStage < gates.Length && gates[releasedStage]) StartCoroutine(OpenGate(releasedStage));
            };
            Notify(releasedStage == 0 ? "Aren despierta y reúne su fuerza para abrir la cripta."
                : releasedStage == 1 ? "Nara rompe el sello que cierra el santuario."
                : "La última llama despierta el altar. Elian puede abrir el paso.", 12f);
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
            // Stage and FreedCount provide stable gameplay state for a later audio integration.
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
            Vector3 proposed = Vector3.MoveTowards(wispBase, destination, guideSpeed * Time.deltaTime);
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
            else if (stage == 2) WardCount = Mathf.Clamp(count,0,3);
        }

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

        public void ResetCourseGuide(Vector3 position)
        {
            InvalidateGuideNavigation();
            guideStage = -1;
            if (!wisp) return;
            wisp.position = wispBase = position;
            foreach (var trail in wisp.GetComponentsInChildren<TrailRenderer>()) trail.Clear();
            foreach (var particle in wisp.GetComponentsInChildren<ParticleSystem>()) particle.Clear();
        }

        public void SummonGuide(Vector3 position)
        {
            GuideSummoned = true;
            if (wisp) wisp.gameObject.SetActive(true);
            ResetCourseGuide(position);
            if (wisp) foreach (var particles in wisp.GetComponentsInChildren<ParticleSystem>()) particles.Play();
        }

        void CompleteJourney()
        {
            Completed = true;
            focused = null;
            player.CanControl = false;
            player.SetPointerLock(false);
        }

        public void RestartJourney()
        {
            StopAllCoroutines();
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

        static bool RestartPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.R);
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
            return "Finalizar en el portal · E.";
        }

        string Prompt()
        {
            if (!focused) return "";
            if (focused.kind == InteractionKind.Exit) return finalPortal ? finalPortal.ExitPrompt(this) : "Acercate al portal";
            if (focused.stage != Stage) return "Este guardián todavía no puede ser liberado";
            if (focused.kind == InteractionKind.Guardian && ActiveEncounter && !ActiveEncounter.IsReady)
                return "Hablar con el guardián";
            if (focused.kind == InteractionKind.Trial) return ActiveTrial && ActiveEncounter.IsReady ? ActiveTrial.Prompt(focused) : "Hablar primero con el guardián";
            if (ActiveTrial && !ActiveTrial.IsComplete && focused.kind == InteractionKind.Guardian) return Stage == 1 ? "Recuperar los recuerdos" : "Llevar la llama al altar";
            if (focused.kind == InteractionKind.Memory) return "Recuperar brasa";
            if (focused.kind == InteractionKind.Sequence) return "Encender " + focused.displayName;
            if (focused.kind == InteractionKind.Ward) return "Encender brasero de refugio";
            if (Stage == 0 && MemoryCount < 3) return "Brasas · " + MemoryCount + " / 3";
            if (ActiveCourse && !ActiveCourse.IsComplete) return "Faltan luces por recuperar";
            if (Stage == 1 && SequenceCount < 3) return "Ecos · " + SequenceCount + " / 3";
            if (Stage == 2 && WardCount < 3) return "Braseros · " + WardCount + " / 3";
            return Stage == 2 ? "Mantener E · liberar al guardián" : "Liberar al guardián";
        }

        void EnsureStyles()
        {
            if (smallStyle != null) return;
            smallStyle = Style(13, new Color(0.7f, 0.77f, 0.76f));
            bodyStyle = Style(16, white);
            headingStyle = Style(20, white, FontStyle.Bold);
            titleStyle = Style(38, white, FontStyle.Bold);
            keyStyle = Style(18, cyan, FontStyle.Bold);
            keyStyle.alignment = TextAnchor.MiddleCenter;
        }

        static GUIStyle Style(int size, Color color, FontStyle weight = FontStyle.Normal)
        {
            var result = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = weight, wordWrap = true };
            result.normal.textColor = color;
            return result;
        }

        static void Fill(Rect rectangle, Color color)
        {
            Color before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rectangle, Texture2D.whiteTexture);
            GUI.color = before;
        }

        void OnGUI()
        {
            EnsureStyles();
            Matrix4x4 previous = GUI.matrix;
            float scale = Mathf.Max(0.6f, Screen.height / 900f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            Color panel = new Color(0.025f, 0.045f, 0.049f, 0.83f);

            Fill(new Rect(28, 28, 330, 84), panel);
            Fill(new Rect(28, 28, 3, 84), gold);
            GUI.Label(new Rect(45, 39, 295, 28), "GUARDIANES DEL UMBRAL", headingStyle);
            string[] places = { "JARDÍN DE LAS BRASAS", "CRIPTA DE LOS ECOS", "SANTUARIO DEL ALBA", "EL UMBRAL DESPIERTA" };
            string areaName = weather ? weather.CurrentAreaName.ToUpperInvariant() : places[Mathf.Clamp(Stage, 0, 3)];
            GUI.Label(new Rect(45, 76, 295, 22), areaName, smallStyle);
            Fill(new Rect(width - 208, 28, 180, 84), panel);
            GUI.Label(new Rect(width - 192, 40, 155, 27), FreedCount + " / 3  LIBERADOS", bodyStyle);
            for (int i = 0; i < 3; i++) Fill(new Rect(width - 190 + i * 49, 82, 38, 3), i < FreedCount ? cyan : new Color(0.35f, 0.39f, 0.36f));

            if (ActiveTrial is GuardianFlameTrial flame && flame.IsActive && !flame.IsComplete && !IsIntroducingGuardian)
            {
                Fill(new Rect(width - 238, 126, 210, 94), panel);
                string wind = flame.Phase == GuardianFlameTrial.WindPhase.Calm ? "VIENTO EN CALMA"
                    : flame.Phase == GuardianFlameTrial.WindPhase.Warning ? "SE ACERCA UNA RÁFAGA" : "RÁFAGA";
                Color flameTint = flame.IsSheltered ? cyan : flame.Phase == GuardianFlameTrial.WindPhase.Gust ? new Color(1,.4f,.2f) : gold;
                GUI.Label(new Rect(width-220,137,178,24),wind,smallStyle);
                GUI.Label(new Rect(width-220,165,178,24),flame.IsCarrying ? "Llama · " + Mathf.CeilToInt(flame.Charge*100) + "%" : "Antorcha apagada",smallStyle);
                Fill(new Rect(width-220,199,174,4),new Color(.16f,.21f,.22f));
                if(flame.IsCarrying)Fill(new Rect(width-220,199,174*flame.Charge,4),flameTint);
            }
            if (!Completed)
            {
                if (!string.IsNullOrEmpty(Objective()))
                {
                    Fill(new Rect(28, height - 126, 330, 70), panel);
                    GUI.Label(new Rect(44, height - 115, 295, 20), "OBJETIVO", smallStyle);
                    GUI.Label(new Rect(44, height - 91, 295, 28), Objective(), bodyStyle);
                }
                string progress = ActiveTrial ? ActiveTrial.ProgressLabel : Stage == 0 ? "Brasas  " + MemoryCount + " / 3"
                    : Stage == 1 ? "Sellos  " + SequenceCount + " / 3"
                    : Stage == 2 ? (WardCount < 3 ? "Braseros  " + WardCount + " / 3"
                        : "Sostené E durante " + guardianHoldSeconds.ToString("0.#") + " segundos")
                    : "Un último paso hacia el amanecer";
                GUI.Label(new Rect(30, height - 46, 560, 22), "WASD  mover     ESPACIO  saltar     SHIFT  correr", smallStyle);
                GUI.Label(new Rect(30, height - 26, 560, 22), "MOUSE  mirar     E  interactuar     ESC  cursor", smallStyle);
                GUI.Label(new Rect(width - 330, height - 43, 300, 24), progress, smallStyle);
                if (player && player.PointerLocked && !IsIntroducingGuardian)
                {
                    Fill(new Rect(width * 0.5f - 2, height * 0.5f - 2, 4, 4), focused ? cyan : new Color(1f, 1f, 1f, 0.65f));
                    if (focused)
                    {
                        float boxWidth = 510;
                        Rect promptBox = new Rect((width - boxWidth) * 0.5f, height * 0.66f, boxWidth, 78);
                        Fill(promptBox, panel);
                        Fill(new Rect(promptBox.x, promptBox.y, 2, promptBox.height), cyan);
                        bool showInteractionKey = focused.kind != InteractionKind.Trial || !ActiveTrial || ActiveTrial.ShowsInteractionKey(focused);
                        if (showInteractionKey) Fill(new Rect(promptBox.x + 15, promptBox.y + 16, 43, 43), new Color(0.1f, 0.24f, 0.25f, 0.9f));
                        if (showInteractionKey) GUI.Label(new Rect(promptBox.x + 15, promptBox.y + 16, 43, 43), "E", keyStyle);
                        GUI.Label(new Rect(promptBox.x + 73, promptBox.y + 12, boxWidth - 86, 30), Prompt(), bodyStyle);
                        GUI.Label(new Rect(promptBox.x + 73, promptBox.y + 44, boxWidth - 86, 24), focused.displayName, smallStyle);
                        if (holdProgress > 0f) Fill(new Rect(promptBox.x, promptBox.yMax - 3, boxWidth * holdProgress / guardianHoldSeconds, 3), cyan);
                    }
                }
                else if (player && player.CanControl)
                {
                    Fill(new Rect(width * 0.5f - 220, height * 0.45f, 440, 94), panel);
                    GUI.Label(new Rect(width * 0.5f - 197, height * 0.45f + 17, 394, 30), "EL CAMINO TE ESPERA", headingStyle);
                    GUI.Label(new Rect(width * 0.5f - 197, height * 0.45f + 52, 394, 28), "Hacé clic para volver a mirar y caminar.", bodyStyle);
                }
                if (Time.time < noticeUntil && !string.IsNullOrEmpty(notice) && !(ActiveEncounter && ActiveEncounter.CurrentDialogue != null))
                {
                    float noticeWidth = Mathf.Min(680, width - 80);
                    Fill(new Rect((width - noticeWidth) * 0.5f, 137, noticeWidth, 62), panel);
                    GUI.Label(new Rect((width - noticeWidth) * 0.5f + 18, 150, noticeWidth - 36, 42), notice, bodyStyle);
                }
                if (ActiveEncounter && ActiveEncounter.CurrentDialogue != null)
                {
                    float dialogueWidth = Mathf.Min(820, width - 70);
                    float dialogueX = (width - dialogueWidth) * .5f;
                    float dialogueY = height * .53f;
                    const float dialogueHeight = 225;
                    Fill(new Rect(dialogueX, dialogueY, dialogueWidth, dialogueHeight), new Color(.015f,.028f,.032f,.94f));
                    Fill(new Rect(dialogueX, dialogueY, 3, dialogueHeight), gold);
                    string speaker = Stage == 0 ? "AREN · LA ÚLTIMA BRASA" : Stage == 1 ? "NARA · LA MEMORIA DE LA PIEDRA" : "ELIAN · LA PROMESA DEL ALBA";
                    GUI.Label(new Rect(dialogueX + 28, dialogueY + 20, dialogueWidth - 56, 32), speaker, headingStyle);
                    GUI.Label(new Rect(dialogueX + 28, dialogueY + 68, dialogueWidth - 56, 105), ActiveEncounter.CurrentDialogue, bodyStyle);
                    string advance = ActiveEncounter.CanAdvanceDialogue ? "E / ESPACIO  ·  continuar cuando estés listo" : "Escuchando al guardián…";
                    GUI.Label(new Rect(dialogueX + 28, dialogueY + 187, dialogueWidth - 56, 24), advance + "       " + (ActiveEncounter.DialogueIndex + 1) + " / " + ActiveEncounter.dialogueLines.Length, smallStyle);
                    Fill(new Rect(dialogueX + 28, dialogueY + 176, (dialogueWidth - 56) * ActiveEncounter.DialogueProgress, 2), new Color(.98f,.72f,.37f,.55f));
                }
            }
            else
            {
                Fill(new Rect(0, 0, width, height), new Color(0.015f, 0.03f, 0.035f, 0.76f));
                float left = width * 0.5f - 300;
                Fill(new Rect(left, height * 0.32f, 600, 270), panel);
                Fill(new Rect(left, height * 0.32f, 600, 3), gold);
                GUI.Label(new Rect(left + 36, height * 0.32f + 27, 530, 30), "TRES LUCES · UN NUEVO AMANECER", smallStyle);
                GUI.Label(new Rect(left + 36, height * 0.32f + 68, 530, 60), "El umbral es libre", titleStyle);
                GUI.Label(new Rect(left + 36, height * 0.32f + 141, 530, 55), "Reuniste las brasas, recuperaste los recuerdos y protegiste la última llama. Los tres guardianes son libres.", bodyStyle);
                GUI.Label(new Rect(left + 36, height * 0.32f + 218, 530, 30), "R  ·  Volver a recorrer el santuario", bodyStyle);
            }
            GUI.matrix = previous;
        }
    }
}
