using System;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>Physical jumping route for the torch trial; its checkpoint is the last lit brazier.</summary>
    [DefaultExecutionOrder(180)]
    public sealed class GuardianFlameParkour : MonoBehaviour
    {
        public GuardianFlameTrial trial;
        public GuardianPlayer player;
        public Transform[] landings = Array.Empty<Transform>();
        public Collider[] supports = Array.Empty<Collider>();
        public Transform[] guideTargets = Array.Empty<Transform>();
        public Transform[] entryGuideTargets = Array.Empty<Transform>();
        public int[] brazierLandings = Array.Empty<int>();
        public Transform[] recoveryPoints = Array.Empty<Transform>();
        public bool HasStarted { get; private set; }
        public int LastLandingIndex { get; private set; } = -1;
        public int CurrentLandingIndex { get; private set; } = -1;
        public int FallCount { get; private set; }
        public int EntryGuideIndex { get; private set; }
        public Transform EntryGuideTarget => !HasStarted && EntryGuideIndex < entryGuideTargets.Length
            ? entryGuideTargets[EntryGuideIndex] : null;
        float recoveryUntil;
        public int SavedLandingIndex => brazierLandings.Length > 0 && trial
            ? brazierLandings[Mathf.Clamp(trial.CheckpointIndex, 0, brazierLandings.Length - 1)] : 0;
        public Transform GuideTarget
        {
            get
            {
                if (!HasStarted || !trial || !trial.IsCarrying) return null;
                int targetBrazier = Mathf.Min(trial.CheckpointIndex + 1, brazierLandings.Length - 1);
                if (targetBrazier < 0 || brazierLandings.Length == 0) return null;
                int target = brazierLandings[targetBrazier];
                if (!IsFinalFork(LastLandingIndex)) target = Mathf.Min(LastLandingIndex + 1, target);
                return target >= 0 && target < guideTargets.Length ? guideTargets[target] : null;
            }
        }
        void Awake()
        {
            if (!trial) trial = GetComponent<GuardianFlameTrial>();
            if (!player && trial && trial.level) player = trial.level.player;
            ResetRoute();
        }
        void Update() => Step();
        public void Step()
        {
            if (!trial || !player || !trial.IsActive || trial.IsComplete || !trial.level || trial.level.Stage != trial.stage
                || trial.level.IsIntroducingGuardian || trial.level.IsReleasingGuardian || !player.CanControl) return;
            CurrentLandingIndex = GroundSupport();
            if (!HasStarted)
            {
                // Route the approach around the suspended first stone, then toward the wide west opening.
                if (EntryGuideTarget && player.IsGrounded && landings.Length > 0 && landings[0]
                    && player.transform.position.y < landings[0].position.y - .25f)
                {
                    Vector3 offset = EntryGuideTarget.position - player.transform.position; offset.y = 0;
                    if (offset.sqrMagnitude <= .35f * .35f) EntryGuideIndex++;
                }
                return;
            }
            if (CurrentLandingIndex >= 0)
            {
                if (!TryReachLanding(CurrentLandingIndex))
                    Recover("Seguí las piedras hasta el próximo brasero.");
                return;
            }
            // Only a real landing off the course is a fall. Mid-air descent between stones is valid.
            if (player.IsGrounded && Time.time >= recoveryUntil)
                Recover("Caíste. Volvés al último brasero encendido.");
        }
        public void BeginRoute()
        {
            HasStarted = true;
            LastLandingIndex = Mathf.Max(LastLandingIndex, SavedLandingIndex);
            CurrentLandingIndex = GroundSupport();
        }
        public bool CanUseBrazier(int index)
        {
            if (!player || index < 0 || index >= brazierLandings.Length) return false;
            int support = GroundSupport();
            if (support != brazierLandings[index]) return false;
            if (!HasStarted) return index == 0;
            // Input runs before Update: accept physical contact with the next stone on the E frame.
            return TryReachLanding(support);
        }
        // The two stones between the last shelter and the altar are parallel paths.
        bool IsFinalFork(int index)
        {
            int end = brazierLandings.Length - 1;
            if (end < 1) return false;
            int shelter = brazierLandings[end - 1], altar = brazierLandings[end];
            return altar - shelter == 3 && index > shelter && index < altar;
        }
        bool TryReachLanding(int index)
        {
            int next = LastLandingIndex + 1;
            // Skip either stone, never both. Going back does not erase progress.
            if (index > next && !(index == next + 1 && IsFinalFork(next))) return false;
            LastLandingIndex = Mathf.Max(LastLandingIndex, index);
            return true;
        }
        public int GroundSupport()
        {
            if (!player || !player.IsGrounded) return -1;
            var foot = player.transform.position;
            int nearest = -1; float score = float.PositiveInfinity;
            for (int i = 0; i < supports.Length; i++)
            {
                var surface = supports[i];
                if (!surface || !surface.enabled || !surface.gameObject.activeInHierarchy) continue;
                var bounds = surface.bounds; float height = foot.y - bounds.max.y;
                if (height < -.12f || height > .18f) continue;
                var closest = surface.ClosestPoint(new Vector3(foot.x, bounds.center.y, foot.z));
                float gap = new Vector2(closest.x - foot.x, closest.z - foot.z).magnitude;
                if (gap > .22f) continue;
                float candidate = Mathf.Abs(height) + gap;
                if (candidate < score) { nearest = i; score = candidate; }
            }
            return nearest;
        }
        public void Recover(string message)
        {
            if (!HasStarted || !trial || trial.IsComplete || !player || Time.time < recoveryUntil || recoveryPoints.Length == 0) return;
            int checkpoint = Mathf.Clamp(trial.CheckpointIndex, 0, recoveryPoints.Length - 1);
            var safe = recoveryPoints[checkpoint]; if (!safe) return;
            FallCount++; LastLandingIndex = SavedLandingIndex; CurrentLandingIndex = -1;
            recoveryUntil = Time.time + .3f;
            trial.ReturnToSafeBrazier();
            player.RespawnAt(safe.position, safe.rotation);
            trial.level.ShowNotice(message, 3.2f);
        }
        public void ResetRoute()
        {
            HasStarted = false; LastLandingIndex = CurrentLandingIndex = -1; FallCount = EntryGuideIndex = 0; recoveryUntil = 0;
        }
    }
}
