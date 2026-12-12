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

        void Update()
        {
            Refresh(false);
            if (!node || node.Resolved) return;
            float phase = Time.time * 1.7f + node.order * 1.37f + node.stage;
            if (core)
            {
                core.localScale = coreScale * (1f + Mathf.Sin(phase) * pulseAmount);
                core.localPosition = corePosition + Vector3.up * (Mathf.Sin(phase * .8f) * .025f);
                core.localRotation = coreRotation * Quaternion.Euler(0, Time.time * spinSpeed, 0);
            }
            for (int i = 0; i < orbitRings.Length; i++) if (orbitRings[i])
                orbitRings[i].localRotation = ringRotations[i] * Quaternion.Euler(0, 0, Time.time * spinSpeed * (i == 0 ? 1f : -.7f));
        }

        public void Refresh(bool force = false)
        {
            Initialize();
            bool resolved = !node || node.Resolved;
            if (!force && resolved == lastResolved) return;
            lastResolved = resolved;
            if (resolved) { StopParticles(); IsEmitting = false; return; }
            ClearBurst();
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
            var colors = new MaterialPropertyBlock();
            colors.SetColor("_EmissiveColor", moving ? new Color(4f, 2.1f, .3f) : new Color(6f, 4.2f, 1.5f));
            renderer.SetPropertyBlock(colors);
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
