using System;
using UnityEngine;

namespace GuardianesDelUmbral
{
    [DisallowMultipleComponent]
    public sealed class GuardianOrbVisual : MonoBehaviour
    {
        public GuardianInteractable node;
        public Transform core;
        public Transform[] orbitRings = Array.Empty<Transform>();
        public ParticleSystem[] sparks = Array.Empty<ParticleSystem>();
        public float pulseAmount = .055f;
        public float spinSpeed = 19f;
        public bool IsEmitting { get; private set; }

        Vector3 coreScale, corePosition;
        Quaternion coreRotation;
        Quaternion[] ringRotations;
        bool initialized, lastResolved;
        ParticleSystem flash, embers;
        static readonly Color Pearl = new Color(1f, .72f, .94f);
        static readonly Color Rose = new Color(1f, .24f, .65f);
        static readonly Color Violet = new Color(.6f, .38f, 1f);
        MaterialPropertyBlock tint;

        void Awake() => Initialize();
        void OnEnable() { Initialize(); Refresh(true); }
        void OnDisable() { StopParticles(); ClearBurst(); IsEmitting = false; }

        void Initialize()
        {
            if (initialized) return;
            if (!node) node = GetComponent<GuardianInteractable>();
            if (core) { coreScale = core.localScale; corePosition = core.localPosition; coreRotation = core.localRotation; }
            ringRotations = new Quaternion[orbitRings.Length];
            for (int i = 0; i < orbitRings.Length; i++) if (orbitRings[i]) ringRotations[i] = orbitRings[i].localRotation;
            initialized = true;
        }

        // Only tint collectible embers. Guardian markers also use this component.
        internal void ApplyEmberColors()
        {
            if (!node || node.kind != InteractionKind.Memory) return;
            if (node.glow) node.glow.color = Rose;
            if (core && core.TryGetComponent<Renderer>(out var center)) Tint(center, Pearl, 1f, 1.65f);
            for (int i = 0; i < orbitRings.Length; i++)
            {
                if (!orbitRings[i] || !orbitRings[i].TryGetComponent<LineRenderer>(out var ring)) continue;
                ring.widthMultiplier = i == 0 ? .009f : .0075f;
                Tint(ring, i == 0 ? Rose : Violet, .62f, .95f);
            }
            for (int i = 0; i < sparks.Length; i++)
                if (sparks[i] && sparks[i].TryGetComponent<ParticleSystemRenderer>(out var particles))
                    Tint(particles, i == 0 ? Violet : Rose, i == 0 ? .44f : .8f, i == 0 ? .68f : 1.35f);
        }

        void Tint(Renderer target, Color color, float alpha, float emission)
        {
            tint ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(tint);
            tint.SetColor("_UnlitColor", new Color(color.r, color.g, color.b, alpha));
            tint.SetColor("_EmissiveColor", color * emission);
            target.SetPropertyBlock(tint);
        }

        void Update()
        {
            Refresh(false);
            if (!node || node.Resolved) return;
            bool ember = node.kind == InteractionKind.Memory;
            float phase = Time.time * 1.7f + node.order * 1.37f + node.stage;
            if (core)
            {
                float pulse = Mathf.Sin(phase) * pulseAmount;
                core.localScale = coreScale * (ember ? 1.1f + pulse * 1.5f : 1f + pulse);
                core.localPosition = corePosition + Vector3.up * (Mathf.Sin(phase * .8f) * .025f);
                core.localRotation = coreRotation * Quaternion.Euler(0, Time.time * spinSpeed, 0);
            }
            for (int i = 0; i < orbitRings.Length; i++) if (orbitRings[i])
            {
                float tilt = ember ? Mathf.Sin(phase * .65f) * (i == 0 ? 16f : -16f) : 0f;
                float spin = Time.time * spinSpeed * (i == 0 ? 1f : -.7f);
                orbitRings[i].localRotation = ringRotations[i] * Quaternion.Euler(tilt, 0, spin);
            }
        }

        public void Refresh(bool force = false)
        {
            Initialize();
            bool resolved = !node || node.Resolved;
            if (!force && resolved == lastResolved) return;
            lastResolved = resolved;
            if (resolved) { StopParticles(); IsEmitting = false; return; }
            ClearBurst();
            ApplyEmberColors();
            foreach (var system in sparks) if (system)
            { system.Clear(true); system.Play(true); }
            IsEmitting = true;
        }

        // The pickup hides the orbit and its looping emitters immediately. The burst lives
        // on the interaction root instead, at the last visible position of the floating core.
        internal void PlayPickupBurst()
        {
            if (!flash) flash = CreateBurst("Destello", 0);
            if (!embers) embers = CreateBurst("Chispas de brasa", 1);
            Vector3 origin = core ? core.position : transform.position;
            if (flash)
            {
                flash.transform.position = origin;
                flash.Emit(new ParticleSystem.EmitParams { velocity = Vector3.zero, startSize = .94f, startLifetime = .17f }, 1);
                flash.Emit(new ParticleSystem.EmitParams { velocity = Vector3.zero, startSize = .42f, startLifetime = .12f }, 1);
                flash.Emit(16);
            }
            if (embers)
            {
                embers.transform.position = origin;
                embers.Emit(54);
            }
        }

        ParticleSystem CreateBurst(string label, int source)
        {
            if (source >= sparks.Length || !sparks[source] ||
                !sparks[source].TryGetComponent<ParticleSystemRenderer>(out var original)) return null;
            bool moving = source == 1;
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var burst = child.AddComponent<ParticleSystem>();
            burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = burst.main;
            main.playOnAwake = main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = moving ? new ParticleSystem.MinMaxCurve(.32f, .64f) : new ParticleSystem.MinMaxCurve(.5f, .84f);
            main.startSpeed = moving ? new ParticleSystem.MinMaxCurve(1.3f, 3.6f) : new ParticleSystem.MinMaxCurve(.3f, .95f);
            main.startSize = moving ? new ParticleSystem.MinMaxCurve(.028f, .082f) : new ParticleSystem.MinMaxCurve(.022f, .059f);
            main.gravityModifier = moving ? .34f : 0f;
            main.maxParticles = moving ? 54 : 18;
            var emission = burst.emission;
            emission.enabled = false;
            var shape = burst.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .065f;
            var size = burst.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, 0));

            var renderer = burst.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = original.sharedMaterial;
            if (moving)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 1f;
                renderer.velocityScale = .052f;
                var velocity = burst.velocityOverLifetime;
                velocity.enabled = true;
                velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, .2f));
            }
            Tint(renderer, moving ? Rose : Pearl, moving ? .8f : .52f, moving ? 4f : 6f);
            return burst;
        }

        void ClearBurst()
        {
            if (flash) flash.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (embers) embers.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void StopParticles()
        {
            foreach (var system in sparks) if (system) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
