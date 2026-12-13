using System;
using System.Collections.Generic;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>An ordered jumping route with persistent progress and a walkable, guided recovery.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class GuardianPlatformCourse : MonoBehaviour
    {
        const string LavaFallEvent = "Play_Jugador_cae_en_lava";

        public GuardianLevel level;
        public GuardianPlayer player;
        [Range(0, 2)] public int stage;
        public GuardianEncounter encounter;
        public Transform startPoint;
        public Transform[] entryRoute = Array.Empty<Transform>();
        [Tooltip("Ground-level corridor points, ordered from the far end of the trial back toward its first support.")]
        public Transform[] returnRoute = Array.Empty<Transform>();
        public Transform[] landings = Array.Empty<Transform>();
        public Collider[] landingColliders = Array.Empty<Collider>();
        public GuardianInteractable[] rewards = Array.Empty<GuardianInteractable>();
        public int[] rewardLandingIndices = Array.Empty<int>();
        public BoxCollider fallVolume;
        [Tooltip("This course restarts only when its authored lava physically touches the player.")]
        public bool lavaContactOnly;
        public float failBelowY = .45f;
        [Min(.1f)] public float guideHeight = 1.7f;
        // Retained for serialized scenes authored before manual recovery. Falls no longer fade or teleport.
        [Min(.05f)] public float fadeSeconds = .16f;
        public int[] stormLandings = Array.Empty<int>();
        [Min(1f)] public float stormCycleSeconds = 4.5f;
        [Min(.5f)] public float stormSafeSeconds = 2.6f;
        [Min(0f)] public float stormLandingGrace = .2f;

        public int LastLandingIndex { get; private set; } = -1;
        public int CurrentLandingIndex { get; private set; } = -1;
        public int CourseProgress => LastLandingIndex + 1;
        public int FallCount { get; private set; }
        public int EntryRouteIndex { get; private set; }
        public bool IsActive { get; private set; }
        public bool IsComplete { get; private set; }
        public bool IsRecovering { get; private set; }
        public int RecoveryLandingIndex { get; private set; } = -1;
        public int RecoveryGoalIndex { get; private set; } = -1;
        public int ReturnRouteIndex { get; private set; } = -1;
        public bool IsRespawning => false;
        public float Fade => 0f;
        public bool IsReady => !encounter || encounter.IsReady;
        public float StormPhase => Mathf.Repeat(Time.time - stormCycleStart, Mathf.Max(1f, stormCycleSeconds));
        public bool IsStormSafe => !IsReady || IsComplete || StormPhase < Mathf.Min(stormSafeSeconds, stormCycleSeconds);
        public float SecondsUntilCalm => IsStormSafe ? 0 : stormCycleSeconds - StormPhase;
        public int NextLandingIndex => Mathf.Clamp(LastLandingIndex + 1, 0, Mathf.Max(0, landings.Length - 1));

        int previousGroundLanding = -1;
        int lastPhysicalLanding = -1;
        bool recoveryRejoined;
        float stormCycleStart, stormLandedAt;
        readonly RaycastHit[] groundHits = new RaycastHit[48];
        readonly RaycastHit[] walkHits = new RaycastHit[48];
        readonly Collider[] walkOverlaps = new Collider[48];
        Vector3[] recoveryDetour = Array.Empty<Vector3>();
        int recoveryDetourIndex;
        float nextReturnRouteCheck;

        void Awake()
        {
            if (!level) level = FindFirstObjectByType<GuardianLevel>();
            if (!player) player = level ? level.player : FindFirstObjectByType<GuardianPlayer>();
        }

        void Update()
        {
            if (!level || !player || level.Stage != stage || !IsReady
                || level.IsReleasingGuardian || (encounter && encounter.IsStarting)) return;
            if (landings == null || landingColliders == null || landings.Length == 0) return;

            CurrentLandingIndex = GroundLanding();
            if (CurrentLandingIndex != previousGroundLanding)
            { stormLandedAt = Time.time; previousGroundLanding = CurrentLandingIndex; }
            RegisterLanding(CurrentLandingIndex);
            // Finishing is a latched achievement. Stepping off the last stone must never erase it.
            RefreshCompletion();
            if (IsComplete) return;

            if (!lavaContactOnly && IsActive && !IsRecovering && IsStormLanding(CurrentLandingIndex) && !IsStormSafe
                && Time.time - stormLandedAt > stormLandingGrace)
            {
                BeginRecovery(true);
                return;
            }

            if (IsRecovering)
            {
                // Stay on the ground route until the player physically reaches a safe support.
                return;
            }

            RefreshCompletion();
            if (!lavaContactOnly && IsActive && !IsComplete && HasFallen()) BeginRecovery(false);
        }

        void RegisterLanding(int support)
        {
            if (support < 0 || !IsLandingSafe(support)) return;
            // Real contact is progress: running downhill, dropping or skipping a reachable stone
            // is just as valid as pressing Space. Collected fragments are the objective.
            LastLandingIndex = Mathf.Max(LastLandingIndex, support);
            lastPhysicalLanding = support;
            EntryRouteIndex = entryRoute.Length;
            IsActive = !IsComplete;
            if (IsRecovering)
            {
                IsRecovering = false;
                RecoveryLandingIndex = RecoveryGoalIndex = ReturnRouteIndex = -1;
                recoveryRejoined = false;
                recoveryDetour = Array.Empty<Vector3>(); recoveryDetourIndex = 0;
            }
        }

        internal int GroundLanding()
        {
            if (!player || player.VerticalSpeed > .1f) return -1;
            Vector3 foot = player.transform.position;
            int count = Physics.SphereCastNonAlloc(foot + Vector3.up * .3f, .17f, Vector3.down,
                groundHits, .53f, ~0, QueryTriggerInteraction.Ignore);
            int result = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < landingColliders.Length && i < landings.Length; i++)
            {
                var surface = landingColliders[i];
                if (!surface || !surface.enabled || !surface.gameObject.activeInHierarchy || !landings[i]) continue;
                Bounds bounds = surface.bounds;
                float heightDifference = foot.y - bounds.max.y;
                // Grounded at the edge still counts: the player's capsule can overlap the top while
                // its centre is just outside the box. Never accept a side contact from the floor below.
                if (heightDifference < -.13f || heightDifference > .18f) continue;
                Vector3 horizontalSample = new Vector3(foot.x, bounds.center.y, foot.z);
                Vector3 closest = surface.ClosestPoint(horizontalSample);
                float horizontalGap = new Vector2(closest.x - foot.x, closest.z - foot.z).magnitude;
                if (horizontalGap > .22f) continue;
                bool supported = player.IsGrounded;
                for (int hit = 0; hit < count && !supported; hit++)
                    if (groundHits[hit].collider == surface && groundHits[hit].normal.y > .5f
                        && heightDifference <= .11f) supported = true;
                if (!supported) continue;
                float score = Mathf.Abs(heightDifference) + horizontalGap;
                if (score < nearest) { nearest = score; result = i; }
            }
            return result;
        }

        bool HasFallen()
        {
            if (CurrentLandingIndex >= 0 || !player.IsGrounded) return false;
            // A brief edge/coyote-time gap is not a failed jump. Failure begins only after touching
            // the walkable ground below the supports, never merely while descending toward one.
            return player.transform.position.y < failBelowY;
        }

        public bool IsStormLanding(int landing)
        {
            if (landing < 0) return false;
            foreach (int index in stormLandings) if (index == landing) return true;
            return false;
        }

        public bool IsLandingSafe(int landing) => !IsStormLanding(landing) || IsStormSafe;

        bool AllRewardsCollected()
        {
            if (rewards == null || rewards.Length != 3) return false;
            for (int i = 0; i < rewards.Length; i++) if (!rewards[i] || !rewards[i].Resolved) return false;
            return true;
        }

        /// <summary>Call immediately after resolving a reward; does not depend on the next grounded frame.</summary>
        public void RefreshCompletion()
        {
            if (IsComplete || !IsReady || landings.Length == 0
                || !AllRewardsCollected()) return;
            IsComplete = true;
            IsActive = IsRecovering = false;
            RecoveryLandingIndex = RecoveryGoalIndex = ReturnRouteIndex = -1;

        }

        public bool CanCollect(GuardianInteractable reward)
        {
            if (!reward || !IsReady || !player) return false;
            int support = GroundLanding();
            // Interactions update before this component; accept the landing on the same E frame.
            RegisterLanding(support);
            for (int i = 0; i < rewards.Length && i < rewardLandingIndices.Length; i++)
                if (rewards[i] == reward)
                    return support == rewardLandingIndices[i]
                        && IsLandingSafe(support);
            return false;
        }

        public bool TryGetGuidePosition(out Vector3 position)
        {
            position = transform.position;
            if (!IsReady || landings == null || landings.Length == 0 || IsComplete) return false;
            if (IsRecovering)
            {
                if (!recoveryRejoined && CurrentLandingIndex < 0 && TryReturnCorridor(out position)) return true;
                int recoveryTarget = Mathf.Clamp(RecoveryLandingIndex, 0, landings.Length - 1);
                if (!IsLandingSafe(recoveryTarget) && lastPhysicalLanding >= 0) recoveryTarget = lastPhysicalLanding;
                if (!landings[recoveryTarget]) return false;
                position = landings[recoveryTarget].position + Vector3.up * guideHeight;
                return true;
            }
            if (LastLandingIndex < 0 && player)
            {
                while (EntryRouteIndex < entryRoute.Length)
                {
                    var point = entryRoute[EntryRouteIndex];
                    Vector3 delta = point ? point.position - player.transform.position : Vector3.zero;
                    delta.y = 0;
                    if (point && delta.sqrMagnitude >= 4f)
                    { position = point.position; return true; }
                    EntryRouteIndex++;
                }
            }
            int target = NextLandingIndex;
            for (int i = 0; i < rewards.Length && i < rewardLandingIndices.Length; i++)
                if (rewards[i] && !rewards[i].Resolved && rewardLandingIndices[i] <= LastLandingIndex)
                { target = rewardLandingIndices[i]; break; }
            // Backtracking to a missed echo also follows every stone, rather than cutting across air.
            if (lastPhysicalLanding >= 0)
                target = Mathf.Clamp(target, Mathf.Max(0, lastPhysicalLanding - 1), Mathf.Min(landings.Length - 1, lastPhysicalLanding + 1));
            if (!IsLandingSafe(target) && lastPhysicalLanding >= 0) target = lastPhysicalLanding;
            if (!landings[target]) return false;
            position = landings[target].position + Vector3.up * guideHeight;
            return true;
        }

        bool TryReturnCorridor(out Vector3 position)
        {
            position = player ? player.transform.position + Vector3.up * guideHeight : transform.position;
            if (!player || returnRoute.Length == 0) return false;
            if (ReturnRouteIndex < 0)
            {
                if (Time.time < nextReturnRouteCheck) return true;
                nextReturnRouteCheck = Time.time + .75f;
                ReturnRouteIndex = ClosestReturnPoint();
                // No known safe path: stay with the player and re-evaluate, never point through stone.
                if (ReturnRouteIndex < 0) return true;
            }
            while (recoveryDetourIndex < recoveryDetour.Length)
            {
                Vector3 corner = recoveryDetour[recoveryDetourIndex];
                Vector3 delta = corner - player.transform.position; delta.y = 0;
                if (delta.sqrMagnitude > .09f)
                { position = corner + Vector3.up * guideHeight; return true; }
                recoveryDetourIndex++;
            }
            while (ReturnRouteIndex < returnRoute.Length)
            {
                var point = returnRoute[ReturnRouteIndex];
                Vector3 delta = point ? point.position - player.transform.position : Vector3.zero;
                delta.y = 0;
                if (point && delta.sqrMagnitude > 1.6f)
                {
                    if (player.IsGrounded && Time.time >= nextReturnRouteCheck)
                    {
                        nextReturnRouteCheck = Time.time + .75f;
                        if (!WalkSegmentClear(player.transform.position, point.position))
                        {
                            ReturnRouteIndex = ClosestReturnPoint();
                            if (recoveryDetour.Length > 0)
                            { position = recoveryDetour[0] + Vector3.up * guideHeight; return true; }
                            if (ReturnRouteIndex < 0) return true;
                            point = returnRoute[ReturnRouteIndex];
                        }
                    }
                    position = point.position + Vector3.up * guideHeight; return true;
                }
                ReturnRouteIndex++;
            }
            return false;
        }

        int ClosestReturnPoint()
        {
            recoveryDetour = Array.Empty<Vector3>(); recoveryDetourIndex = 0;
            int nearest = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < returnRoute.Length; i++)
            {
                if (!returnRoute[i]) continue;
                Vector3 delta = returnRoute[i].position - player.transform.position;
                delta.y = 0;
                float distance = delta.sqrMagnitude;
                if (distance < best && WalkSegmentClear(player.transform.position, returnRoute[i].position))
                { nearest = i; best = distance; }
            }
            return nearest >= 0 ? nearest : BuildReturnDetour();
        }

        int BuildReturnDetour()
        {
            // The baked mesh intentionally excludes summoned stones. A short visibility graph of
            // their expanded corners supplies the missing detour when a fall lands on the far side.
            var nodes = new List<Vector3> { player.transform.position };
            var goals = new List<int> { -1 };
            float floorY = player.transform.position.y;
            foreach (var surface in landingColliders)
            {
                if (!surface || !surface.enabled) continue;
                Bounds bounds = surface.bounds;
                float left = bounds.min.x - .55f, right = bounds.max.x + .55f;
                float bottom = bounds.min.z - .55f, top = bounds.max.z + .55f;
                nodes.Add(new Vector3(left, floorY, bottom)); goals.Add(-1);
                nodes.Add(new Vector3(left, floorY, top)); goals.Add(-1);
                nodes.Add(new Vector3(right, floorY, bottom)); goals.Add(-1);
                nodes.Add(new Vector3(right, floorY, top)); goals.Add(-1);
            }
            for (int i = 0; i < returnRoute.Length; i++) if (returnRoute[i])
            { var p = returnRoute[i].position; p.y = floorY; nodes.Add(p); goals.Add(i); }
            var costs = new float[nodes.Count]; var previous = new int[nodes.Count]; var visited = new bool[nodes.Count];
            for (int i = 0; i < costs.Length; i++) { costs[i] = float.PositiveInfinity; previous[i] = -1; }
            costs[0] = 0;
            for (int pass = 0; pass < nodes.Count; pass++)
            {
                int current = -1; float cost = float.PositiveInfinity;
                for (int i = 0; i < nodes.Count; i++) if (!visited[i] && costs[i] < cost) { current = i; cost = costs[i]; }
                if (current < 0) break;
                if (goals[current] >= 0)
                {
                    var reverse = new List<Vector3>(); int cursor = current;
                    while (cursor > 0) { reverse.Add(nodes[cursor]); cursor = previous[cursor]; }
                    reverse.Reverse(); recoveryDetour = reverse.ToArray();
                    return goals[current];
                }
                visited[current] = true;
                for (int next = 1; next < nodes.Count; next++)
                {
                    if (visited[next]) continue;
                    float candidate = cost + Vector3.Distance(nodes[current], nodes[next]);
                    if (candidate >= costs[next] || !WalkSegmentClear(nodes[current], nodes[next])) continue;
                    costs[next] = candidate; previous[next] = current;
                }
            }
            return -1;
        }

        bool WalkSegmentClear(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from; delta.y = 0;
            float distance = delta.magnitude;
            if (distance < .02f) return true;
            Vector3 direction = delta / distance;
            int hitCount = Physics.CapsuleCastNonAlloc(from + Vector3.up * .36f, from + Vector3.up * 1.52f,
                .25f, direction, walkHits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++) if (BlocksWalk(walkHits[i].collider)) return false;
            // Casts miss a collider already touching the capsule at the starting point. Sampling
            // catches movement deeper into that obstacle while allowing a short step away from it.
            int samples = Mathf.Max(1, Mathf.CeilToInt(distance / .18f));
            for (int sample = 1; sample <= samples; sample++)
            {
                Vector3 foot = from + direction * (distance * sample / samples);
                int count = Physics.OverlapCapsuleNonAlloc(foot + Vector3.up * .36f, foot + Vector3.up * 1.52f,
                    .25f, walkOverlaps, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++) if (BlocksWalk(walkOverlaps[i])) return false;
            }
            return true;
        }

        bool BlocksWalk(Collider obstacle) => obstacle && !obstacle.transform.IsChildOf(player.transform)
            && !obstacle.GetComponentInParent<GuardianInteractable>();
        /// <summary>Legacy retry entry point: return on foot, retaining route and collected fragments.</summary>
        public void RetryCourse()
        {
            if (lavaContactOnly) return;
            RefreshCompletion();
            if (!IsReady || IsComplete || !level || level.Stage != stage || !player) return;
            if (!IsRecovering) BeginRecovery(false);
        }

        void BeginRecovery(bool wind)
        {
            if (IsComplete || IsRecovering) return;
            FallCount++;
            IsRecovering = true;
            RecoveryGoalIndex = Mathf.Max(0, LastLandingIndex);
            RecoveryLandingIndex = 0;
            ReturnRouteIndex = -1;
            recoveryDetour = Array.Empty<Vector3>(); recoveryDetourIndex = 0; nextReturnRouteCheck = 0;
            recoveryRejoined = false;
            lastPhysicalLanding = -1;
            if (wind && CurrentLandingIndex > 0)
            {
                // The gust denies the unsafe foothold but leaves control in the player's hands.
                RecoveryLandingIndex = Mathf.Min(RecoveryGoalIndex, CurrentLandingIndex - 1);
                recoveryRejoined = true;
            }
            if (wind) level.ShowNotice("Ráfaga de viento.", 2f);
        }

        /// <summary>Only the authored lava calls this after physical capsule contact.</summary>
        public void RespawnFromLava(GuardianLavaHazard lava)
        {
            if (!lavaContactOnly || !lava || lava.course != this || !lava.IsTouchingPlayer()
                || !IsReady || !level || level.Stage != stage || !player || !startPoint
                || level.IsIntroducingGuardian || level.IsReleasingGuardian) return;
            // Keep collected brasas and the latched completion. The safe last bank never calls this.
            FallCount++;
            LastLandingIndex = CurrentLandingIndex = previousGroundLanding = lastPhysicalLanding = -1;
            IsRecovering = false;
            IsActive = !IsComplete;
            RecoveryLandingIndex = RecoveryGoalIndex = ReturnRouteIndex = -1;
            recoveryDetour = Array.Empty<Vector3>(); recoveryDetourIndex = 0;
            recoveryRejoined = false;
            EntryRouteIndex = entryRoute.Length;
            if (AkSoundEngine.IsInitialized())
                AkSoundEngine.PostEvent(LavaFallEvent, player.gameObject);
            player.RespawnAt(startPoint.position + Vector3.up * .04f, startPoint.rotation);
            level.ShowNotice("Tocaste la lava. Volvés al primer apoyo; tus brasas siguen guardadas.", 3.5f);
        }

        public void PrepareCourseFromStart()
        {
            EntryRouteIndex = entryRoute.Length;
        }

        public void ResetCourse()
        {
            LastLandingIndex = CurrentLandingIndex = -1;
            IsActive = IsComplete = IsRecovering = false;
            RecoveryLandingIndex = RecoveryGoalIndex = ReturnRouteIndex = -1;
            recoveryDetour = Array.Empty<Vector3>(); recoveryDetourIndex = 0; nextReturnRouteCheck = 0;
            recoveryRejoined = false;
            previousGroundLanding = lastPhysicalLanding = -1;
            stormCycleStart = Time.time;
            EntryRouteIndex = 0;
            FallCount = 0;
        }
    }
}
