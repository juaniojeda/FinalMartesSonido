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

        void Awake() => Initialize();
        void OnEnable() { Initialize(); Refresh(true); }
        void OnDisable() { StopParticles(); IsEmitting = false; }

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
            foreach (var system in sparks) if (system)
            { system.Clear(true); system.Play(true); }
            IsEmitting = true;
        }

        void StopParticles()
        {
            foreach (var system in sparks) if (system) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
