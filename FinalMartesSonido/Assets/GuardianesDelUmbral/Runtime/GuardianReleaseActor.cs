using System;
using System.Collections;
using UnityEngine;

namespace GuardianesDelUmbral
{
    // The forest encounters and the council use the same order: Aren, Nara, Elian.
    internal readonly struct GuardianSounds
    {
        readonly string actionEvent;
        internal readonly string Steps, Passage, Wake, Stand, Sit, IntroSit, Protect;

        GuardianSounds(string actions, string steps, string passage,
            string wake = null, string stand = null, string sit = null, string introSit = null,
            string protect = null)
        {
            actionEvent = actions;
            Steps = steps;
            Passage = passage;
            Wake = wake;
            Stand = stand;
            Sit = sit;
            IntroSit = introSit;
            Protect = protect;
        }

        internal static GuardianSounds ForStage(int stage) => stage switch
        {
            0 => new GuardianSounds("Play_Acciones_Aren", "Play_Random_Aren_Pasos", "Porton",
                wake: "Despertar"),
            1 => new GuardianSounds("Play_Acciones_Nara", "Play_Random_Pasos_Nara", "Raices",
                stand: "Levantarse", sit: "Sentarse"),
            2 => new GuardianSounds("Play_Acciones_Elian", "Play_Random_Pasos_Elian", "Arboles",
                stand: "Levantarse", sit: "Sentarse", introSit: "Sentarse_Dialogo", protect: "Amparo"),
            _ => default
        };

        internal uint PostAction(GameObject emitter, string action)
        {
            // Each container only has its own subset of Acciones, with no default.
            if (actionEvent == null || action == null || !emitter || !AkSoundEngine.IsInitialized())
                return AkSoundEngine.AK_INVALID_PLAYING_ID;
            if (!emitter.TryGetComponent<AkGameObj>(out _)) emitter.AddComponent<AkGameObj>();
            if (AkSoundEngine.SetSwitch("Acciones", action, emitter) != AKRESULT.AK_Success)
                return AkSoundEngine.AK_INVALID_PLAYING_ID;
            return AkSoundEngine.PostEvent(actionEvent, emitter);
        }
    }

    [DisallowMultipleComponent]
    public sealed class GuardianReleaseActor : MonoBehaviour
    {
        internal GuardianSounds Sounds { get; set; }
        static readonly int WalkState = Animator.StringToHash("Walk");

        // In all three Walk_Loop clips the toes settle at frames 9 and 81 of 141–142.
        const float LeftContact = .0636f, RightContact = .5724f;
        float previousWalkTime;
        int lastWalkFrame = -1;
        uint actionPlayingId, releaseGesturePlayingId, stepPlayingId;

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
                PlayActionSound(Sounds.Wake ?? Sounds.Stand);
                Play("TalkWake"); yield return Wait(talkWakeSeconds, run); if (run != version) yield break;
                PlayActionSound(Sounds.IntroSit ?? Sounds.Sit);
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
            if (!wasProtectingFlame) PlayActionSound(Sounds.Stand);
            Play(wasProtectingFlame ? "PushEnd" : "Stand");
            float elapsed = 0;
            float riseDuration = wasProtectingFlame ? Mathf.Max(.8f,pushEndSeconds) : standSeconds;
            while (elapsed < riseDuration && run == version)
            { elapsed += Time.deltaTime; FadeCage((wasProtectingFlame ? .45f : 1f) * (1f - Mathf.SmoothStep(0, 1, elapsed / .75f))); yield return null; }
            if (run != version) yield break;
            if (captivity) captivity.SetActive(false);
            foreach (var point in approachPoints)
            { if (!point) continue; yield return WalkTo(point, run); if (run != version) yield break; }
            PlayActionSound("Ataque_Puerta");
            Play("PushStart"); yield return Wait(pushStartSeconds, run); if (run != version) yield break;
            Play("Push");
            yield return Wait(Mathf.Max(.1f, castSeconds * passageMoment), run); if (run != version) yield break;
            if (passage)
            {
                if (!passage.IsOpen && !passage.IsOpening) PlayActionSound(Sounds.Passage);
                yield return passage.OpenRoutine();
            }
            else yield return Wait(castSeconds, run);
            if (run != version) yield break;
            PassageOpened = true; openPassage?.Invoke();
            // Let the opening's audio tail finish underneath the guardian's last gesture.
            releaseGesturePlayingId = Sounds.PostAction(gameObject, "Gesto_Final_Puerta");
            Play("PushEnd"); yield return Wait(pushEndSeconds, run); if (run != version) yield break;
            if (restPoint) { yield return WalkTo(restPoint, run); if (run != version) yield break; }
            PlayActionSound(Sounds.Sit);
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
                Vector3 from = transform.position;
                Vector3 next = Vector3.MoveTowards(from, target.position, Mathf.Max(.1f, walkSpeed) * Time.deltaTime);
                if (next.x != from.x || next.z != from.z) lastWalkFrame = Time.frameCount;
                transform.position = next;
                yield return null;
            }
            if (!target || run != version) yield break;
            transform.position = target.position;
            while (Quaternion.Angle(transform.rotation, target.rotation) > 2f && run == version)
            { transform.rotation = Quaternion.RotateTowards(transform.rotation, target.rotation, turnSpeed * Time.deltaTime); yield return null; }
            if (run == version) transform.rotation = target.rotation;
        }

        void PlayActionSound(string action)
        {
            if (action == null || !AkSoundEngine.IsInitialized()) return;
            StopSound(ref actionPlayingId);
            actionPlayingId = Sounds.PostAction(gameObject, action);
        }

        void LateUpdate()
        {
            if (CurrentAction != "Walk" || !animator || !animator.isActiveAndEnabled || Time.deltaTime <= 0f) return;
            var state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != WalkState) return;
            float now = state.normalizedTime;
            // Track the gait through in-place turns without sounding a footfall or catching up afterwards.
            if (lastWalkFrame == Time.frameCount && (CrossedContact(previousWalkTime, now, LeftContact)
                || CrossedContact(previousWalkTime, now, RightContact)))
                PlayFootstep();
            previousWalkTime = now;
        }

        // normalizedTime includes the loop count. A frame can straddle a contact or a loop boundary.
        static bool CrossedContact(float previous, float current, float phase) =>
            Mathf.FloorToInt(current - phase) > Mathf.FloorToInt(previous - phase);

        void PlayFootstep()
        {
            if (Sounds.Steps == null || !AkSoundEngine.IsInitialized()) return;
            if (!TryGetComponent<AkGameObj>(out _)) gameObject.AddComponent<AkGameObj>();
            StopSound(ref stepPlayingId);
            stepPlayingId = AkSoundEngine.PostEvent(Sounds.Steps, gameObject);
        }

        static void StopSound(ref uint playingId)
        {
            if (playingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(playingId, 80);
            playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void StopActorSounds()
        {
            StopSound(ref actionPlayingId);
            StopSound(ref releaseGesturePlayingId);
            StopSound(ref stepPlayingId);
            lastWalkFrame = -1;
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
                StopSound(ref actionPlayingId);
                FadeCage(1);
                if (HasIntroduced && !IsReleasing && !IsReleased) Play("Ready");
            }
        }

        IEnumerator ProtectFlameRoutine()
        {
            int run = version;
            if (animator) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            PlayActionSound(Sounds.Stand);
            Play("Stand"); yield return Wait(standSeconds,run);
            if (run != version || !IsProtectingFlame) yield break;
            PlayActionSound(Sounds.Protect);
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
