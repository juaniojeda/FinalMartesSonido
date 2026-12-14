using System;
using System.Collections;
using UnityEngine;

namespace GuardianesDelUmbral
{
    [DisallowMultipleComponent]
    public sealed class GuardianReleaseActor : MonoBehaviour
    {
        const string ActionEvent = "Play_Random_Container_Accion";
        const string DoorOpenEvent = "Play_Puerta_Bien_Venido";
        const string StepEvent = "Play_Guardian_Pasos_Random";
        static readonly int WalkState = Animator.StringToHash("Walk");

        // In all three Walk_Loop clips the toes settle at frames 9 and 81 of 141–142.
        const float LeftContact = .0636f, RightContact = .5724f;
        float previousWalkTime;
        bool? hasStepEvent;
        uint actionPlayingId, stepPlayingId;

        public Animator animator;
        public GameObject captivity;
        public Transform[] approachPoints = Array.Empty<Transform>();
        public GuardianPassage passage;
        public Transform restPoint;
        public bool startsSeated;
        [Min(.1f)] public float walkSpeed = 1.25f;
        [Min(1f)] public float turnSpeed = 150f;
        public float talkWakeSeconds = 3.5f, talkSitSeconds = 2.2f, talkSeconds = 2.7f, standSeconds = 3f;
        public float pushStartSeconds = 1.7f, pushEndSeconds = 1f;
        // Retained serialized timings and states keep existing scene tooling compatible.
        public float wakeSeconds = 3f, prepareSeconds = 1f, castSeconds = 1.4f, releaseSeconds = 1f, restEnterSeconds = 3f;
        [Range(0f, 1f)] public float passageMoment = .45f;
        public bool IsReleased { get; private set; }
        public bool IsReleasing { get; private set; }
        public bool PassageOpened { get; private set; }
        public bool HasIntroduced { get; private set; }
        public bool IsIntroducing { get; private set; }
        public bool IsReady => HasIntroduced && !IsIntroducing && !IsReleasing && !IsReleased;
        public string CurrentAction { get; private set; } = "Captive";

        public bool IsProtectingFlame { get; private set; }
        Coroutine protectionRoutine;

        Renderer[] cageRenderers;
        ParticleSystem[] cageParticles;
        float[] particleRates;
        Color[] baseColors, baseEmission;
        MaterialPropertyBlock block;
        Vector3 modelPosition, homePosition;
        Quaternion modelRotation, homeRotation;
        bool initialized, conversationPrepared;
        int version;

        void Awake() => Initialize();
        void Start() => ResetCaptivity();

        void Initialize()
        {
            if (initialized) return;
            homePosition = transform.position; homeRotation = transform.rotation;
            if (!animator) animator = GetComponentInChildren<Animator>(true);
            if (animator)
            { modelPosition = animator.transform.localPosition; modelRotation = animator.transform.localRotation; animator.applyRootMotion = false; }
            cageRenderers = captivity ? captivity.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
            cageParticles = captivity ? captivity.GetComponentsInChildren<ParticleSystem>(true) : Array.Empty<ParticleSystem>();
            particleRates = new float[cageParticles.Length]; baseColors = new Color[cageRenderers.Length]; baseEmission = new Color[cageRenderers.Length];
            for (int i = 0; i < cageRenderers.Length; i++)
            {
                var material = cageRenderers[i].sharedMaterial;
                baseColors[i] = material && material.HasProperty("_UnlitColor") ? material.GetColor("_UnlitColor") : Color.white;
                baseEmission[i] = material && material.HasProperty("_EmissiveColor") ? material.GetColor("_EmissiveColor") : Color.black;
            }
            for (int i = 0; i < cageParticles.Length; i++) particleRates[i] = cageParticles[i].emission.rateOverTimeMultiplier;
            block = new MaterialPropertyBlock(); initialized = true;
        }

        public IEnumerator IntroductionRoutine() { yield return IntroRoutine(null); }

        public IEnumerator IntroRoutine(Action onSummonMoment)
        {
            Initialize();
            int run = version;
            yield return PrepareConversationRoutine();
            if (!conversationPrepared || run != version) yield break;
            yield return Wait(talkSeconds, run);
            if (run == version) yield return FinishConversationRoutine(onSummonMoment);
        }

        public IEnumerator PrepareConversationRoutine()
        {
            Initialize();
            if (HasIntroduced || IsIntroducing || IsReleasing || IsReleased) yield break;
            int run = version; IsIntroducing = true;
            if (animator) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (!startsSeated)
            {
                // A seated guardian speaks immediately. Leave room for the first line.
                PlayActionSound();
                Play("TalkWake"); yield return Wait(talkWakeSeconds, run); if (run != version) yield break;
                Play("TalkSit"); yield return Wait(talkSitSeconds, run); if (run != version) yield break;
            }
            Play("Talk");
            conversationPrepared = true;
        }

        public IEnumerator FinishConversationRoutine(Action onSummonMoment)
        {
            Initialize();
            if (HasIntroduced || IsReleasing || IsReleased) yield break;
            int run = version;
            if (!conversationPrepared) yield return PrepareConversationRoutine();
            if (!conversationPrepared || run != version) yield break;
            Play("Talk");
            yield return Wait(.65f, run); if (run != version) yield break;
            onSummonMoment?.Invoke();
            yield return Wait(.45f, run); if (run != version) yield break;
            Play("Ready"); HasIntroduced = true; IsIntroducing = false; conversationPrepared = false;
        }

        public IEnumerator ReleaseRoutine(Action openPassage)
        {
            Initialize();
            if (IsReleased || IsReleasing || IsIntroducing) yield break;
            int run = version;
            if (!HasIntroduced) { yield return IntroRoutine(null); if (run != version) yield break; }
            bool wasProtectingFlame = IsProtectingFlame;
            if (protectionRoutine != null) { StopCoroutine(protectionRoutine); protectionRoutine = null; }
            IsProtectingFlame = false;
            IsReleasing = true;
            if (animator) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (!wasProtectingFlame) PlayActionSound();
            Play(wasProtectingFlame ? "PushEnd" : "Stand");
            float elapsed = 0;
            float riseDuration = wasProtectingFlame ? Mathf.Max(.8f,pushEndSeconds) : standSeconds;
            while (elapsed < riseDuration && run == version)
            { elapsed += Time.deltaTime; FadeCage((wasProtectingFlame ? .45f : 1f) * (1f - Mathf.SmoothStep(0, 1, elapsed / .75f))); yield return null; }
            if (run != version) yield break;
            if (captivity) captivity.SetActive(false);
            foreach (var point in approachPoints)
            { if (!point) continue; yield return WalkTo(point, run); if (run != version) yield break; }
            Play("PushStart"); yield return Wait(pushStartSeconds, run); if (run != version) yield break;
            Play("Push");
            yield return Wait(Mathf.Max(.1f, castSeconds * passageMoment), run); if (run != version) yield break;
            PlayActionSound(passage ? DoorOpenEvent : ActionEvent);
            if (passage) yield return passage.OpenRoutine();
            else yield return Wait(castSeconds, run);
            if (run != version) yield break;
            PassageOpened = true; openPassage?.Invoke();
            Play("PushEnd"); yield return Wait(pushEndSeconds, run); if (run != version) yield break;
            if (restPoint) { yield return WalkTo(restPoint, run); if (run != version) yield break; }
            PlayActionSound();
            Play("RestEnter"); yield return Wait(restEnterSeconds, run); if (run != version) yield break;
            Play("Rest"); IsReleasing = false; IsReleased = true;
            if (animator) animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }

        IEnumerator WalkTo(Transform target, int run)
        {
            // Continue the same gait through waypoints instead of restarting the left foot.
            if (CurrentAction != "Walk" && target && Vector3.Distance(transform.position, target.position) > .025f)
            {
                previousWalkTime = 0f;
                Play("Walk");
            }
            while (target && Vector3.Distance(transform.position, target.position) > .025f && run == version)
            {
                Vector3 direction = target.position - transform.position; direction.y = 0;
                if (direction.sqrMagnitude > .001f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), turnSpeed * Time.deltaTime);
                transform.position = Vector3.MoveTowards(transform.position, target.position, Mathf.Max(.1f, walkSpeed) * Time.deltaTime);
                yield return null;
            }
            if (!target || run != version) yield break;
            transform.position = target.position;
            while (Quaternion.Angle(transform.rotation, target.rotation) > 2f && run == version)
            { transform.rotation = Quaternion.RotateTowards(transform.rotation, target.rotation, turnSpeed * Time.deltaTime); yield return null; }
            if (run == version) transform.rotation = target.rotation;
        }

        void PlayActionSound(string eventName = ActionEvent)
        {
            if (AkSoundEngine.IsInitialized())
                actionPlayingId = AkSoundEngine.PostEvent(eventName, gameObject);
        }

        void LateUpdate()
        {
            if (CurrentAction != "Walk" || !animator || !animator.isActiveAndEnabled || Time.deltaTime <= 0f) return;
            var state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != WalkState) return;
            float now = state.normalizedTime;
            if (CrossedContact(previousWalkTime, now, LeftContact) || CrossedContact(previousWalkTime, now, RightContact))
                PlayFootstep();
            previousWalkTime = now;
        }

        // normalizedTime includes the loop count. A frame can straddle a contact or a loop boundary.
        static bool CrossedContact(float previous, float current, float phase) =>
            Mathf.FloorToInt(current - phase) > Mathf.FloorToInt(previous - phase);

        void PlayFootstep()
        {
            if (!AkSoundEngine.IsInitialized()) return;
            // Keep the stone-step fallback for older copies of SB_IA.
            if (!hasStepEvent.HasValue)
            {
                uint count = 16;
                using var objects = new AkObjectInfoArray((int)count);
                var result = AkSoundEngine.QueryAudioObjectIDs(StepEvent, ref count, objects);
                hasStepEvent = count > 0 && (result == AKRESULT.AK_Success || result == AKRESULT.AK_PartialSuccess);
            }
            if (hasStepEvent.Value)
                stepPlayingId = AkSoundEngine.PostEvent(StepEvent, gameObject);
            else if (AkSoundEngine.SetSwitch("Superficie", "Pasos_Piedra", gameObject) == AKRESULT.AK_Success)
                stepPlayingId = AkSoundEngine.PostEvent("Play_Pasos", gameObject);
        }

        void StopActorSounds()
        {
            if (AkSoundEngine.IsInitialized())
            {
                if (actionPlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID) AkSoundEngine.StopPlayingID(actionPlayingId, 80);
                if (stepPlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID) AkSoundEngine.StopPlayingID(stepPlayingId, 80);
            }
            actionPlayingId = stepPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
            hasStepEvent = null;
        }

        void OnDisable() => StopActorSounds();

        IEnumerator Wait(float seconds, int run)
        { float elapsed = 0; while (elapsed < Mathf.Max(0, seconds) && run == version) { elapsed += Time.deltaTime; yield return null; } }

        public void ResetCaptivity()
        {
            Initialize(); version++; StopAllCoroutines();
            StopActorSounds();
            IsReleased = IsReleasing = PassageOpened = HasIntroduced = IsIntroducing = false;
            conversationPrepared = false; IsProtectingFlame = false; protectionRoutine = null;
            transform.SetPositionAndRotation(homePosition, homeRotation);
            if (animator)
            {
                animator.transform.localPosition = modelPosition; animator.transform.localRotation = modelRotation;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.applyRootMotion = false;
                if (animator.layerCount > 1) animator.SetLayerWeight(1, 0);
                animator.Play("Captive", 0, 0); animator.Update(0);
            }
            CurrentAction = "Captive";
            if (captivity) captivity.SetActive(true);
            for (int i = 0; i < cageRenderers.Length; i++) if (cageRenderers[i]) cageRenderers[i].SetPropertyBlock(null);
            for (int i = 0; i < cageParticles.Length; i++) if (cageParticles[i])
            { var emission = cageParticles[i].emission; emission.rateOverTimeMultiplier = particleRates[i]; cageParticles[i].Clear(true); cageParticles[i].Play(true); }
            if (passage) passage.ResetPassage();
        }

        public void SetProtectingFlame(bool active)
        {
            Initialize();
            if (IsProtectingFlame == active) return;
            if (active && (!HasIntroduced || IsIntroducing || IsReleasing || IsReleased)) return;
            if (protectionRoutine != null) { StopCoroutine(protectionRoutine); protectionRoutine = null; }
            IsProtectingFlame = active;
            if (active) protectionRoutine = StartCoroutine(ProtectFlameRoutine());
            else
            {
                FadeCage(1);
                if (HasIntroduced && !IsReleasing && !IsReleased) Play("Ready");
            }
        }

        IEnumerator ProtectFlameRoutine()
        {
            int run = version;
            if (animator) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            PlayActionSound();
            Play("Stand"); yield return Wait(standSeconds,run);
            if (run != version || !IsProtectingFlame) yield break;
            Play("PushStart"); yield return Wait(pushStartSeconds,run);
            if (run != version || !IsProtectingFlame) yield break;
            Play("Push"); FadeCage(.45f);
            protectionRoutine = null;
        }

        void Play(string state)
        {
            CurrentAction = state;
            if (!animator) return;
            if (animator.layerCount > 1)
            {
                animator.SetLayerWeight(1, state == "Talk" ? 1 : 0);
                if (state == "Talk") animator.Play("TalkGesture", 1, 0);
            }
            animator.CrossFadeInFixedTime(state, .18f, 0, 0);
        }

        void FadeCage(float amount)
        {
            for (int i = 0; i < cageRenderers.Length; i++)
            {
                if (!cageRenderers[i]) continue;
                Color color = baseColors[i]; color.a *= amount;
                block.Clear(); block.SetColor("_UnlitColor", color); block.SetColor("_EmissiveColor", baseEmission[i] * amount);
                cageRenderers[i].SetPropertyBlock(block);
            }
            for (int i = 0; i < cageParticles.Length; i++) if (cageParticles[i])
            { var emission = cageParticles[i].emission; emission.rateOverTimeMultiplier = particleRates[i] * amount; }
        }
    }
}
