using UnityEngine;

namespace GuardianesDelUmbral
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AkGameObj))]
    public sealed class GuardianFootsteps : MonoBehaviour
    {
        const string SurfaceGroup = "Superficie";
        const string GrassSwitch = "Pasos_Tierra";
        const string StoneSwitch = "Pasos_Piedra";
        const string RainSwitch = "Pasos_Lluvia";
        const string JumpEvent = "Play_Saltos_Switch";
        const string JumpSwitchGroup = "Saltos";
        const string TakeoffSwitch = "Salto";
        const string LandingSwitch = "Caida";
        const string SprintParameter = "Sprint_Pasos";
        const float MinStepInterval = .5f;

        [SerializeField] AK.Wwise.Event footstepEvent = new AK.Wwise.Event();
        [SerializeField] GuardianBiomeZone stoneZone;
        [SerializeField] GuardianPlatformCourse stoneCourse;
        [SerializeField] GuardianBiomeZone rainZone;
        [SerializeField] GuardianFlameParkour rainCourse;
        [SerializeField, Min(.1f)] float stepDistance = 2.6f;

        float distanceUntilStep;
        float nextStepTime;
        bool hasTouchedGround;
        bool wasGrounded;
        bool? sprintAudioActive;

        void OnEnable() => ResetMovement();
        void OnDisable() => SetSprintAudio(false);

        internal void ResetMovement()
        {
            distanceUntilStep = 0f;
            nextStepTime = 0f;
            hasTouchedGround = false;
            wasGrounded = false;
            SetSprintAudio(false);
        }

        internal void PlayJump()
        {
            hasTouchedGround = true;
            PostJumpEvent(TakeoffSwitch);
        }

        internal void RecordMovement(Vector3 displacement, bool grounded, bool hasMoveInput, bool sprint)
        {
            var horizontalMovement = new Vector2(displacement.x, displacement.z);
            bool movingOnGround = grounded && hasMoveInput && horizontalMovement.sqrMagnitude > .000001f;
            SetSprintAudio(sprint && movingOnGround);

            bool landed = grounded && !wasGrounded && hasTouchedGround;
            wasGrounded = grounded;
            hasTouchedGround |= grounded;

            if (landed)
            {
                distanceUntilStep = stepDistance;
                nextStepTime = Time.time + MinStepInterval;
                PostJumpEvent(LandingSwitch);
                if (IsOnStonePlatform()) PostFootstep(StoneSwitch);
                else if (IsInRainZone()) PostFootstep(RainSwitch);
                return;
            }

            if (!movingOnGround)
            {
                distanceUntilStep = 0f;
                return;
            }

            distanceUntilStep -= horizontalMovement.magnitude;
            if (Time.time < nextStepTime)
            {
                distanceUntilStep = Mathf.Max(0f, distanceUntilStep);
                return;
            }
            if (distanceUntilStep > 0f) return;

            distanceUntilStep = Mathf.Max(0f, distanceUntilStep + stepDistance);
            bool stone = (stoneZone && stoneZone.Contains(transform.position)) || IsOnStonePlatform();
            PostFootstep(stone ? StoneSwitch : IsInRainZone() ? RainSwitch : GrassSwitch);
        }

        bool IsOnStonePlatform() => (stoneCourse && stoneCourse.GroundLanding() >= 0)
            || (rainCourse && rainCourse.GroundSupport() >= 0);

        bool IsInRainZone() => rainZone && rainZone.Contains(transform.position + Vector3.up * .9f);

        void SetSprintAudio(bool sprinting)
        {
            if (sprintAudioActive == sprinting || !AkSoundEngine.IsInitialized()) return;
            if (AkSoundEngine.SetRTPCValue(SprintParameter, sprinting ? 100f : 0f, gameObject) == AKRESULT.AK_Success)
                sprintAudioActive = sprinting;
        }

        void PostJumpEvent(string action)
        {
            if (AkSoundEngine.IsInitialized()
                && AkSoundEngine.SetSwitch(JumpSwitchGroup, action, gameObject) == AKRESULT.AK_Success)
                AkSoundEngine.PostEvent(JumpEvent, gameObject);
        }

        void PostFootstep(string surface)
        {
            nextStepTime = Time.time + MinStepInterval;
            if (!AkSoundEngine.IsInitialized()) return;
            if (AkSoundEngine.SetSwitch(SurfaceGroup, surface, gameObject) == AKRESULT.AK_Success)
                footstepEvent.Post(gameObject);
        }
    }
}
