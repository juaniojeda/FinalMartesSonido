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
        public RainBiomeController weather;
        public GuardianPlatformCourse platformCourse;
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
            Notify("Seguí la luz. Tres guardianes esperan tu ayuda.", 7f);
        }

        void Update()
        {
            if (!player || !player.viewCamera) return;
            if (Completed)
            {
                if (RestartPressed()) RestartJourney();
                return;
            }
            if (player.PointerLocked && player.CanControl && !IsReleasingGuardian && !(platformCourse && platformCourse.IsRespawning))
            {
                focused = FindFocus();
                if (focused && focused.kind == InteractionKind.Guardian && focused.stage == 2 && Stage == 2 && WardCount >= 3)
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
                return candidate && !candidate.Resolved ? candidate : null;
            }
            return null;
        }

        void Interact(GuardianInteractable item)
        {
            if (!item || item.Resolved || IsReleasingGuardian) return;
            if (item.kind == InteractionKind.Exit)
            {
                if (FreedCount == 3) CompleteJourney();
                else Notify("Primero liberá a los tres guardianes.");
                return;
            }
            if (item.stage != Stage)
            {
                Notify(item.stage > Stage ? "La luz te espera en el santuario anterior." : "Este santuario ya descansa.");
                return;
            }
            switch (item.kind)
            {
                case InteractionKind.Memory:
                    if (platformCourse && !platformCourse.CanCollect(item))
                    { Notify("Llegá saltando hasta la piedra de esta brasa. Lumbre te muestra el camino."); break; }
                    item.SetResolved(true);
                    MemoryCount++;
                    Notify(MemoryCount < 3 ? "Brasa recuperada · " + MemoryCount + " / 3"
                        : "Las tres brasas están reunidas. Despertá al guardián del jardín.", 5f);
                    break;
                case InteractionKind.Sequence:
                    if (item.order == SequenceCount)
                    {
                        item.SetResolved(true);
                        SequenceCount++;
                        Notify(SequenceCount < 3 ? "Sello " + SequenceCount + " encendido. Buscá el siguiente."
                            : "El orden está completo. Liberá al guardián de la cripta.", 5f);
                    }
                    else
                    {
                        SequenceCount = 0;
                        foreach (var seal in interactions)
                            if (seal && seal.kind == InteractionKind.Sequence) seal.SetResolved(false);
                        ReturnGuideToFirstSeal();
                        Notify("El orden se deshizo. Encendé los sellos I → II → III.", 5f);
                    }
                    break;
                case InteractionKind.Ward:
                    item.SetResolved(true);
                    WardCount++;
                    Notify(WardCount < 3 ? "Farol restaurado · " + WardCount + " / 3. Buscá otra luz entre la lluvia."
                        : "Los tres faroles protegen el santuario. Sostené la luz del último guardián.", 5f);
                    break;
                case InteractionKind.Guardian:
                    if (Stage == 0 && MemoryCount < 3) Notify("Reuní las tres brasas del jardín antes de despertar al guardián.");
                    else if (Stage == 0 && platformCourse && !platformCourse.IsComplete) Notify("Completá el sendero de piedras antes de volver junto a Aren.");
                    else if (Stage == 1 && SequenceCount < 3) Notify("Encendé los tres sellos de la cripta en orden: I → II → III.");
                    else if (Stage == 2 && WardCount < 3) Notify("Restaurá los tres faroles para proteger al guardián de la tormenta.");
                    else if (Stage == 2) Notify("Mantené E para liberar al último guardián.");
                    else ReleaseGuardian(item);
                    break;
            }
        }

        void ReleaseGuardian(GuardianInteractable guardian)
        {
            if (!guardian || guardian.Resolved || guardian.stage != Stage || IsReleasingGuardian) return;
            if (Stage == 0 && (MemoryCount < 3 || (platformCourse && !platformCourse.IsComplete))) return;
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
            bool gateMoment = false;
            Action openPassage = () =>
            {
                if (gateMoment) return;
                gateMoment = true;
                if (releasedStage < gates.Length && gates[releasedStage]) StartCoroutine(OpenGate(releasedStage));
            };
            Notify(releasedStage == 0 ? "Aren despierta y reúne su fuerza para abrir la cripta."
                : releasedStage == 1 ? "Nara rompe el sello que cierra el santuario."
                : "Elian responde a los faroles. La tormenta ya no lo retiene.", 12f);
            var actor = releasedStage < actors.Length ? actors[releasedStage] : null;
            if (actor) yield return actor.ReleaseRoutine(openPassage);
            else { openPassage(); yield return new WaitForSeconds(1.3f); }
            if (!gateMoment) openPassage();
            guardian.SetResolved(true);
            FreedCount++;
            Stage = FreedCount;
            IsReleasingGuardian = false;
            Notify(FreedCount == 3 ? "Los tres guardianes son libres. Volvé al umbral del alba."
                : "El guardián abrió el paso y vuelve a descansar. Seguí a Lumbre.", 7f);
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
            if (!wisp || !player) return;
            if (Stage == 0 && platformCourse)
            {
                Vector3 courseDestination;
                bool hasCourseTarget = platformCourse.TryGetGuidePosition(out courseDestination);
                if (!hasCourseTarget && platformCourse.IsComplete)
                {
                    foreach (var item in interactions)
                        if (item && item.kind == InteractionKind.Guardian && item.stage == 0)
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

        public void ResetPlatformTrial()
        {
            if (Stage != 0 || IsReleasingGuardian) return;
            MemoryCount = 0;
            holdProgress = 0;
            focused = null;
            foreach (var item in interactions)
                if (item && item.kind == InteractionKind.Memory && item.stage == 0) item.SetResolved(false);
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
                        if (collider && collider != body) Physics.IgnoreCollision(body, collider, true);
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
            if (platformCourse) platformCourse.ResetCourse();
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
            }
            if (player)
            {
                player.ResetToSpawn();
                RefreshInteractionContacts();
                player.CanControl = true;
                player.SetPointerLock(true);
            }
            Notify("El umbral vuelve a despertar. Seguí la luz.", 5f);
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
            if (IsReleasingGuardian) return "El guardián está respondiendo. Observá cómo abre el paso.";
            if (Stage == 0) return MemoryCount < 3 ? "Seguí a Lumbre y saltá entre las piedras para recuperar las tres brasas."
                : platformCourse && !platformCourse.IsComplete ? "Completá los últimos saltos del sendero."
                : "Las brasas están reunidas. Despertá al guardián.";
            if (Stage == 1) return SequenceCount < 3 ? "Encendé los sellos de la cripta: I → II → III."
                : "Los sellos están alineados. Liberá al guardián.";
            if (Stage == 2) return WardCount < 3 ? "Restaurá tres faroles y protegé al guardián de la tormenta."
                : "El santuario está protegido. Sostené la luz del último guardián.";
            return "Los guardianes son libres. Cruzá el umbral del alba.";
        }

        string Prompt()
        {
            if (!focused) return "";
            if (focused.kind == InteractionKind.Exit) return FreedCount == 3 ? "Cruzar el umbral" : "Faltan guardianes por liberar";
            if (focused.stage != Stage) return "Seguí la luz hacia el santuario activo";
            if (focused.kind == InteractionKind.Memory) return "Recuperar brasa";
            if (focused.kind == InteractionKind.Sequence) return "Encender " + focused.displayName;
            if (focused.kind == InteractionKind.Ward) return "Restaurar farol de protección";
            if (Stage == 0 && MemoryCount < 3) return "Reuní las tres brasas · " + MemoryCount + " / 3";
            if (Stage == 0 && platformCourse && !platformCourse.IsComplete) return "Completá el sendero de saltos";
            if (Stage == 1 && SequenceCount < 3) return "Completá los tres sellos · " + SequenceCount + " / 3";
            if (Stage == 2 && WardCount < 3) return "Restaurá los tres faroles · " + WardCount + " / 3";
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

            if (!Completed)
            {
                Fill(new Rect(28, height - 161, 420, 105), panel);
                GUI.Label(new Rect(44, height - 148, 385, 20), "SEGUÍ LA LUZ", smallStyle);
                GUI.Label(new Rect(44, height - 121, 385, 49), Objective(), bodyStyle);
                string progress = Stage == 0 ? "Brasas  " + MemoryCount + " / 3"
                    : Stage == 1 ? "Sellos  " + SequenceCount + " / 3"
                    : Stage == 2 ? (WardCount < 3 ? "Faroles  " + WardCount + " / 3"
                        : "Sostené E durante " + guardianHoldSeconds.ToString("0.#") + " segundos")
                    : "Un último paso hacia el amanecer";
                GUI.Label(new Rect(30, height - 46, 560, 22), "WASD  mover     ESPACIO  saltar     SHIFT  correr", smallStyle);
                GUI.Label(new Rect(30, height - 26, 560, 22), "MOUSE  mirar     E  interactuar     ESC  cursor", smallStyle);
                GUI.Label(new Rect(width - 330, height - 43, 300, 24), progress, smallStyle);
                if (player && player.PointerLocked)
                {
                    Fill(new Rect(width * 0.5f - 2, height * 0.5f - 2, 4, 4), focused ? cyan : new Color(1f, 1f, 1f, 0.65f));
                    if (focused)
                    {
                        float boxWidth = 510;
                        Rect promptBox = new Rect((width - boxWidth) * 0.5f, height * 0.66f, boxWidth, 78);
                        Fill(promptBox, panel);
                        Fill(new Rect(promptBox.x, promptBox.y, 2, promptBox.height), cyan);
                        Fill(new Rect(promptBox.x + 15, promptBox.y + 16, 43, 43), new Color(0.1f, 0.24f, 0.25f, 0.9f));
                        GUI.Label(new Rect(promptBox.x + 15, promptBox.y + 16, 43, 43), "E", keyStyle);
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
                if (Time.time < noticeUntil && !string.IsNullOrEmpty(notice))
                {
                    float noticeWidth = Mathf.Min(680, width - 80);
                    Fill(new Rect((width - noticeWidth) * 0.5f, 137, noticeWidth, 62), panel);
                    GUI.Label(new Rect((width - noticeWidth) * 0.5f + 18, 150, noticeWidth - 36, 42), notice, bodyStyle);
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
                GUI.Label(new Rect(left + 36, height * 0.32f + 141, 530, 55), "Reuniste las brasas, ordenaste los sellos y encendiste los faroles de la tormenta. Los tres guardianes son libres.", bodyStyle);
                GUI.Label(new Rect(left + 36, height * 0.32f + 218, 530, 30), "R  ·  Volver a recorrer el santuario", bodyStyle);
            }
            GUI.matrix = previous;
        }
    }
}
