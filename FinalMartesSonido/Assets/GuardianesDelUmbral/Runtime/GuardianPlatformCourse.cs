using System;
using System.Collections;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>A short authored jumping route. Only accepted landings unlock its three rewards.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class GuardianPlatformCourse : MonoBehaviour
    {
        public GuardianLevel level;
        public GuardianPlayer player;
        public Transform startPoint;
        public Transform[] landings = Array.Empty<Transform>();
        public Collider[] landingColliders = Array.Empty<Collider>();
        public GuardianInteractable[] rewards = Array.Empty<GuardianInteractable>();
        public int[] rewardLandingIndices = Array.Empty<int>();
        public BoxCollider fallVolume;
        public float failBelowY = .45f;
        [Min(.1f)] public float guideHeight = 1.7f;
        [Min(.05f)] public float fadeSeconds = .16f;

        public int LastLandingIndex { get; private set; } = -1;
        public int CurrentLandingIndex { get; private set; } = -1;
        public int CourseProgress => LastLandingIndex + 1;
        public int FallCount { get; private set; }
        public bool IsActive { get; private set; }
        public bool IsComplete { get; private set; }
        public bool IsRespawning { get; private set; }
        public float Fade { get; private set; }
        public int NextLandingIndex => Mathf.Clamp(LastLandingIndex + 1, 0, Mathf.Max(0, landings.Length - 1));

        int jumpAtPreviousLanding;
        readonly RaycastHit[] groundHits = new RaycastHit[24];

        void Awake()
        {
            if (!level) level = FindFirstObjectByType<GuardianLevel>();
            if (!player) player = level ? level.player : FindFirstObjectByType<GuardianPlayer>();
        }

        void Update()
        {
            if (!level || !player || level.Stage != 0 || IsRespawning || level.IsReleasingGuardian) return;
            if (landings == null || landingColliders == null || landings.Length == 0) return;
            CurrentLandingIndex = GroundLanding();
            if (!IsComplete && CurrentLandingIndex >= 0)
            {
                if (LastLandingIndex < 0 && CurrentLandingIndex == 0)
                {
                    IsActive = true;
                    LastLandingIndex = 0;
                    jumpAtPreviousLanding = player.JumpSerial;
                    level.ShowNotice("Seguí a Lumbre. Saltá entre las piedras y recuperá las tres brasas.", 5f);
                }
                else if (CurrentLandingIndex == LastLandingIndex + 1 && player.JumpSerial > jumpAtPreviousLanding)
                {
                    LastLandingIndex = CurrentLandingIndex;
                    jumpAtPreviousLanding = player.JumpSerial;
                }
            }

            if (!IsComplete && LastLandingIndex == landings.Length - 1
                && CurrentLandingIndex == landings.Length - 1 && AllRewardsCollected())
            {
                IsComplete = true;
                IsActive = false;
                level.ShowNotice("El sendero respondió. Llevá las brasas hasta Aren.", 5f);
            }
            if (IsActive && !IsComplete && HasFallen()) RetryCourse();
        }

        int GroundLanding()
        {
            if (!player.IsGrounded || player.VerticalSpeed > .1f) return -1;
            Vector3 origin = player.transform.position + Vector3.up * .35f;
            int count = Physics.SphereCastNonAlloc(origin, .16f, Vector3.down, groundHits, .65f,
                ~0, QueryTriggerInteraction.Ignore);
            int result = -1;
            float distance = float.PositiveInfinity;
            for (int hit = 0; hit < count; hit++)
            {
                var collider = groundHits[hit].collider;
                if (!collider || collider.transform.IsChildOf(player.transform)) continue;
                for (int i = 0; i < landingColliders.Length; i++)
                    if (landingColliders[i] == collider && groundHits[hit].distance < distance)
                    { result = i; distance = groundHits[hit].distance; }
            }
            return result;
        }

        bool HasFallen()
        {
            if (player.transform.position.y >= failBelowY) return false;
            // The volume describes the authored failure area. A player who exits its footprint below
            // the route is still falling off the route; it must not become a way to bypass the trial.
            return true;
        }

        bool AllRewardsCollected()
        {
            if (rewards == null || rewards.Length != 3) return false;
            for (int i = 0; i < rewards.Length; i++) if (!rewards[i] || !rewards[i].Resolved) return false;
            return true;
        }

        public bool CanCollect(GuardianInteractable reward)
        {
            if (!reward || IsRespawning || !IsActive || !player || !player.IsGrounded) return false;
            for (int i = 0; i < rewards.Length && i < rewardLandingIndices.Length; i++)
                if (rewards[i] == reward)
                    return LastLandingIndex >= rewardLandingIndices[i] && GroundLanding() == rewardLandingIndices[i];
            return false;
        }

        public bool TryGetGuidePosition(out Vector3 position)
        {
            position = transform.position;
            if (landings == null || landings.Length == 0 || IsComplete) return false;
            if (IsRespawning && startPoint)
            { position = startPoint.position + Vector3.up * guideHeight; return true; }
            int target = NextLandingIndex;
            for (int i = 0; i < rewards.Length && i < rewardLandingIndices.Length; i++)
                if (rewards[i] && !rewards[i].Resolved && rewardLandingIndices[i] <= LastLandingIndex)
                { target = rewardLandingIndices[i]; break; }
            if (!landings[target]) return false;
            position = landings[target].position + Vector3.up * guideHeight;
            return true;
        }

        public void RetryCourse()
        {
            if (IsRespawning || IsComplete || !level || level.Stage != 0 || !startPoint) return;
            StartCoroutine(ReturnToStart());
        }

        IEnumerator ReturnToStart()
        {
            IsRespawning = true;
            FallCount++;
            bool controlBefore = player.CanControl;
            player.CanControl = false;
            for (float t = 0; t < fadeSeconds; t += Time.deltaTime)
            { Fade = Mathf.Clamp01(t / fadeSeconds); yield return null; }
            Fade = 1;
            level.ResetPlatformTrial();
            ResetRouteState();
            player.Teleport(startPoint);
            level.RefreshInteractionContacts();
            level.ResetCourseGuide(startPoint.position + Vector3.up * guideHeight);
            yield return null;
            player.CanControl = controlBefore;
            for (float t = 0; t < fadeSeconds; t += Time.deltaTime)
            { Fade = 1f - Mathf.Clamp01(t / fadeSeconds); yield return null; }
            Fade = 0;
            IsRespawning = false;
            level.ShowNotice("Volvamos al inicio del sendero. Lumbre te marca el próximo salto.", 5f);
        }

        void ResetRouteState()
        {
            LastLandingIndex = CurrentLandingIndex = -1;
            IsActive = IsComplete = false;
            jumpAtPreviousLanding = player ? player.JumpSerial : 0;
        }

        public void ResetCourse()
        {
            StopAllCoroutines();
            ResetRouteState();
            IsRespawning = false;
            Fade = 0;
            FallCount = 0;
        }

        void OnGUI()
        {
            if (Fade <= 0) return;
            int depth = GUI.depth; Color color = GUI.color;
            GUI.depth = -1000; GUI.color = new Color(.025f, .035f, .04f, Fade);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = color; GUI.depth = depth;
        }
    }
}
