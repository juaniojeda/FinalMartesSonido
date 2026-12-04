using System;
using System.Collections;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>Visual story sequence only. Sound authoring is reserved for a later Wwise integration.</summary>
    [DisallowMultipleComponent]
    public sealed class GuardianReleaseActor : MonoBehaviour
    {
        public Animator animator;
        public GameObject captivity;
        public float wakeSeconds = 3f;
        public float prepareSeconds = 1f;
        public float castSeconds = 1.4f;
        public float releaseSeconds = 1f;
        public float restEnterSeconds = 3f;
        [Range(0f, 1f)] public float passageMoment = .45f;
        public bool IsReleased { get; private set; }
        public bool IsReleasing { get; private set; }
        public bool PassageOpened { get; private set; }
        public string CurrentAction { get; private set; } = "Captive";

        Renderer[] cageRenderers;
        ParticleSystem[] cageParticles;
        float[] particleRates;
        Color[] baseColors, baseEmission;
        MaterialPropertyBlock block;
        Vector3 modelPosition;
        Quaternion modelRotation;
        bool initialized;

        void Awake() => Initialize();
        void Start() => ResetCaptivity();

        void Initialize()
        {
            if (initialized) return;
            if (!animator) animator = GetComponentInChildren<Animator>(true);
            if (animator)
            {
                modelPosition = animator.transform.localPosition;
                modelRotation = animator.transform.localRotation;
                animator.applyRootMotion = false;
            }
            cageRenderers = captivity ? captivity.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
            cageParticles = captivity ? captivity.GetComponentsInChildren<ParticleSystem>(true) : Array.Empty<ParticleSystem>();
            particleRates = new float[cageParticles.Length];
            baseColors = new Color[cageRenderers.Length];
            baseEmission = new Color[cageRenderers.Length];
            for (int i = 0; i < cageRenderers.Length; i++)
            {
                var material = cageRenderers[i].sharedMaterial;
                baseColors[i] = material && material.HasProperty("_UnlitColor") ? material.GetColor("_UnlitColor") : Color.white;
                baseEmission[i] = material && material.HasProperty("_EmissiveColor") ? material.GetColor("_EmissiveColor") : Color.black;
            }
            for (int i = 0; i < cageParticles.Length; i++) particleRates[i] = cageParticles[i].emission.rateOverTimeMultiplier;
            block = new MaterialPropertyBlock();
            initialized = true;
        }

        public IEnumerator ReleaseRoutine(Action openPassage)
        {
            Initialize();
            if (IsReleased || IsReleasing) yield break;
            IsReleasing = true;
            if (animator) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Play("Wake");
            yield return new WaitForSeconds(Mathf.Max(.1f, wakeSeconds));
            Play("Prepare");
            yield return new WaitForSeconds(Mathf.Max(.1f, prepareSeconds));
            Play("Cast");
            float elapsed = 0f;
            while (elapsed < castSeconds)
            {
                elapsed += Time.deltaTime;
                FadeCage(1f - Mathf.SmoothStep(0f, 1f, elapsed / Mathf.Max(.1f, castSeconds * .7f)));
                if (!PassageOpened && elapsed >= castSeconds * passageMoment)
                {
                    PassageOpened = true;
                    openPassage?.Invoke();
                }
                yield return null;
            }
            if (!PassageOpened) { PassageOpened = true; openPassage?.Invoke(); }
            if (captivity) captivity.SetActive(false);
            Play("Release");
            yield return new WaitForSeconds(Mathf.Max(.1f, releaseSeconds));
            Play("RestEnter");
            yield return new WaitForSeconds(Mathf.Max(.1f, restEnterSeconds));
            Play("Rest");
            IsReleasing = false;
            IsReleased = true;
            if (animator) animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }

        public void ResetCaptivity()
        {
            Initialize();
            StopAllCoroutines();
            IsReleased = IsReleasing = PassageOpened = false;
            if (animator)
            {
                animator.transform.localPosition = modelPosition;
                animator.transform.localRotation = modelRotation;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
                animator.Play("Captive", 0, 0f);
                animator.Update(0f);
            }
            CurrentAction = "Captive";
            if (captivity) captivity.SetActive(true);
            for (int i = 0; i < cageRenderers.Length; i++) if (cageRenderers[i]) cageRenderers[i].SetPropertyBlock(null);
            for (int i = 0; i < cageParticles.Length; i++)
            {
                var emission = cageParticles[i].emission;
                emission.rateOverTimeMultiplier = particleRates[i];
                cageParticles[i].Clear(true);
                cageParticles[i].Play(true);
            }
        }

        void Play(string state)
        {
            CurrentAction = state;
            if (animator) animator.CrossFadeInFixedTime(state, .16f, 0, 0f);
        }

        void FadeCage(float amount)
        {
            for (int i = 0; i < cageRenderers.Length; i++)
            {
                if (!cageRenderers[i]) continue;
                Color color = baseColors[i]; color.a *= amount;
                block.Clear(); block.SetColor("_UnlitColor", color);
                block.SetColor("_EmissiveColor", baseEmission[i] * amount);
                cageRenderers[i].SetPropertyBlock(block);
            }
            for (int i = 0; i < cageParticles.Length; i++)
            { var emission = cageParticles[i].emission; emission.rateOverTimeMultiplier = particleRates[i] * amount; }
        }
    }
}
