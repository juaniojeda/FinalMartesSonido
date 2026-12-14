using System;
using System.Collections.Generic;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>
    /// Controls local weather in the forest and sanctuary and exposes the player's biome to GuardianAmbience.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RainBiomeController : MonoBehaviour
    {
        public GuardianPlayer player;
        public GuardianBiomeZone[] zones = Array.Empty<GuardianBiomeZone>();
        public ParticleSystem rain;
        public ParticleSystem forestLeaves;
        public ParticleSystem groundMist;
        public Light stormFill;
        [Min(.05f)] public float fadeSeconds = 2f;
        [Min(0f)] public float maxEmission = 1200f;
        [Min(1f)] public float emitterHeight = 9.5f;
        [Min(0f)] public float mistEmission = 28f;
        [Tooltip("Existing droplets remain inside the sanctuary for at most this long after exit.")]
        [Range(0f, .95f)] public float exitTailSeconds = .65f;
        public LayerMask shelterLayers = ~0;

        public GuardianBiome CurrentBiome { get; private set; } = GuardianBiome.Forest;
        public float RainIntensity { get; private set; }
        public bool IsSheltered { get; private set; }
        public string CurrentAreaName { get; private set; } = "Bosque del umbral";

        GuardianBiomeZone activeRainZone;
        GuardianBiomeZone lastRainZone;
        GuardianBiomeZone activeForestZone;
        GuardianBiomeZone cryptZone;
        ParticleSystem.Particle[] leafParticles;
        ParticleSystem.Particle[] rainParticles;
        ParticleSystem.Particle[] mistParticles;
        readonly RaycastHit[] roofHits = new RaycastHit[16];
        readonly List<MeshRenderer> rainSurfaces = new List<MeshRenderer>();
        readonly List<Bounds> rainCover = new List<Bounds>();
        float stormIntensity;
        bool initialized;
        float outsideFor;

        void Awake()
        {
            if (!player) player = FindFirstObjectByType<GuardianPlayer>();
            if (zones == null || zones.Length == 0)
                zones = FindObjectsByType<GuardianBiomeZone>(FindObjectsSortMode.None);
            cryptZone = Array.Find(zones, zone => zone && zone.biome == GuardianBiome.Crypt);
            if (stormFill) stormIntensity = stormFill.intensity;
            if (forestLeaves)
            {
                var main = forestLeaves.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                main.prewarm = false;
            }
            ConfigureWorldSimulation(rain);
            ConfigureWorldSimulation(groundMist);
            ConfigureRainCollision();
            EnsureBuffer(rain, ref rainParticles);
            EnsureBuffer(groundMist, ref mistParticles);
            initialized = true;
        }

        void OnEnable()
        {
            RainIntensity = 0f;
            CurrentBiome = GuardianBiome.Forest;
            CurrentAreaName = "Bosque del umbral";
            IsSheltered = false;
            activeRainZone = lastRainZone = null;
            outsideFor = 0f;
            StopAndClear(rain);
            StopAndClear(groundMist);
            if (initialized && stormFill) stormFill.intensity = 0f;
        }

        void Update()
        {
            if (!player)
            {
                RainIntensity = 0;
                activeForestZone = null;
                StopAndClear(rain);
                StopAndClear(groundMist);
                if (stormFill) stormFill.intensity = 0;
                return;
            }

            Vector3 body = player.transform.position + Vector3.up * .9f;
            GuardianBiomeZone selected = null;
            int priority = int.MinValue;
            for (int i = 0; i < zones.Length; i++)
            {
                var zone = zones[i];
                if (zone && zone.priority >= priority && zone.Contains(body))
                { selected = zone; priority = zone.priority; }
            }

            CurrentBiome = selected ? selected.biome : GuardianBiome.Forest;
            CurrentAreaName = selected && !string.IsNullOrEmpty(selected.displayName) ? selected.displayName : "Bosque del umbral";
            activeRainZone = selected && CurrentBiome == GuardianBiome.RainSanctuary ? selected : null;
            IsSheltered = CurrentBiome == GuardianBiome.Crypt || HasRoof(body);
            // A lantern canopy shelters the player without turning off the storm around it.
            bool shouldRain = activeRainZone;

            RainIntensity = CurrentBiome == GuardianBiome.Crypt ? 0f
                : Mathf.MoveTowards(RainIntensity, shouldRain ? 1f : 0f,
                    Time.deltaTime / Mathf.Max(.05f, fadeSeconds));
            if (stormFill) stormFill.intensity = stormIntensity * RainIntensity;
            activeForestZone = CurrentBiome == GuardianBiome.Forest && RainIntensity <= 0f ? selected : null;

            if (shouldRain)
            {
                outsideFor = 0f;
                lastRainZone = activeRainZone;
                if (rain)
                {
                    rain.transform.position = SafeEmitterPosition(activeRainZone);
                    SetEmission(rain, maxEmission * SmoothIntensity(RainIntensity));
                }
                if (groundMist)
                {
                    groundMist.transform.position = activeRainZone.ClampHorizontal(player.transform.position + Vector3.up * .08f);
                    SetEmission(groundMist, mistEmission * SmoothIntensity(RainIntensity));
                }
            }
            else
            {
                outsideFor += Time.deltaTime;
                // Stop creating droplets immediately at the boundary. Intensity still fades for
                // lighting and future ambience parameters, while old droplets stay in the rainy area.
                SetEmission(rain, 0f);
                SetEmission(groundMist, 0f);
                if (CurrentBiome == GuardianBiome.Crypt || outsideFor >= exitTailSeconds)
                {
                    StopAndClear(rain);
                    StopAndClear(groundMist);
                }
            }
        }

        void LateUpdate()
        {
            // Keep the lobby wind and spin. The forest and crypt volumes overlap at the gate.
            if (forestLeaves && activeForestZone)
            {
                if (!forestLeaves.isPlaying)
                {
                    // Fill the canopy on entry, including when starting directly in the forest.
                    forestLeaves.Simulate(5f, false, true, true);
                    forestLeaves.Play(false);
                }
                ClipParticles(forestLeaves, ref leafParticles, activeForestZone, .15f, cryptZone);
            }
            else if (forestLeaves && forestLeaves.isPlaying)
                forestLeaves.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (!player || !lastRainZone) return;
            // Retain only particles in the actual zone footprint. This also handles fast travel or
            // restarting the level without leaving a curtain of rain in the forest/crypt.
            ClipParticles(rain, ref rainParticles, lastRainZone, player.transform.position.y - .12f);
            ClipParticles(groundMist, ref mistParticles, lastRainZone, float.NegativeInfinity);
        }

        bool HasRoof(Vector3 body)
        {
            int count = Physics.RaycastNonAlloc(body, Vector3.up, roofHits, emitterHeight + 1.5f,
                shelterLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = roofHits[i].collider;
                if (collider && !collider.transform.IsChildOf(player.transform)
                    && !collider.transform.IsChildOf(transform)) return true;
            }
            return false;
        }

        static float SmoothIntensity(float value) => value * value * (3f - 2f * value);

        Vector3 SafeEmitterPosition(GuardianBiomeZone zone)
        {
            Vector3 desired = player.transform.position + Vector3.up * emitterHeight;
            if (!zone.volume || rain.shape.shapeType != ParticleSystemShapeType.Box)
                return zone.ClampHorizontal(desired);
            // Keep the whole 17 m emission box inside the biome, not merely its centre.
            // Clipping in LateUpdate handles subsequent drift and oversized/custom shapes.
            var shape = rain.shape;
            Quaternion rotation = Quaternion.Euler(shape.rotation);
            Vector3 half = shape.scale * .5f;
            Transform volumeTransform = zone.volume.transform;
            Vector3 xAxis = volumeTransform.InverseTransformVector(rain.transform.TransformVector(rotation * Vector3.right * half.x));
            Vector3 yAxis = volumeTransform.InverseTransformVector(rain.transform.TransformVector(rotation * Vector3.up * half.y));
            Vector3 zAxis = volumeTransform.InverseTransformVector(rain.transform.TransformVector(rotation * Vector3.forward * half.z));
            var footprint = new Vector2(Mathf.Abs(xAxis.x)+Mathf.Abs(yAxis.x)+Mathf.Abs(zAxis.x),
                Mathf.Abs(xAxis.z)+Mathf.Abs(yAxis.z)+Mathf.Abs(zAxis.z));
            return zone.ClampHorizontal(desired, footprint);
        }

        // Each rising structure has a broad top slab or a slightly wider roof.
        // Renderer bounds follow the lift even while gameplay colliders are disabled.
        internal void TrackRainSurfaces(Transform[] roots)
        {
            rainSurfaces.Clear();
            foreach (var root in roots)
            {
                if (!root) continue;
                MeshRenderer top = null;
                float largestArea = 0f;
                foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (box.isTrigger || !box.TryGetComponent<MeshRenderer>(out var surface)) continue;
                    Vector3 size = Vector3.Scale(box.size, box.transform.lossyScale);
                    float area = Mathf.Abs(size.x * size.z);
                    if (area <= largestArea) continue;
                    largestArea = area;
                    top = surface;
                }
                if (top) rainSurfaces.Add(top);
            }
        }

        void UpdateRainCover(float minimumY)
        {
            rainCover.Clear();
            foreach (var surface in rainSurfaces)
            {
                if (!surface || !surface.enabled || !surface.gameObject.activeInHierarchy) continue;
                Bounds cover = surface.bounds;
                Vector3 min = cover.min, max = cover.max;
                if (max.y < minimumY) continue;
                min.y = minimumY;
                max.y += .47f; // Half the stretched streak at 18 m/s, before its tip enters the roof.
                cover.SetMinMax(min, max);
                rainCover.Add(cover);
            }
        }

        bool UnderCover(Vector3 point)
        {
            foreach (var cover in rainCover)
                if (cover.Contains(point)) return true;
            return false;
        }

        void ConfigureRainCollision()
        {
            if (!rain) return;
            var collision = rain.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.enableDynamicColliders = true;
            collision.collidesWith = shelterLayers;
            collision.lifetimeLoss = 1f;
            collision.sendCollisionMessages = false;
        }

        static void ConfigureWorldSimulation(ParticleSystem particles)
        {
            if (!particles) return;
            var main = particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            main.prewarm = false;
            var emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            emission.burstCount = 0;
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        static void SetEmission(ParticleSystem particles, float rate)
        {
            if (!particles) return;
            var emission = particles.emission;
            emission.rateOverTime = Mathf.Max(0, rate);
            if (rate > .01f && !particles.isPlaying) particles.Play(true);
            else if (rate <= .01f && particles.isPlaying) particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        static void StopAndClear(ParticleSystem particles)
        {
            if (!particles) return;
            var emission = particles.emission;
            emission.rateOverTime = 0;
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        static void EnsureBuffer(ParticleSystem particles, ref ParticleSystem.Particle[] buffer)
        {
            if (!particles) return;
            int capacity = Mathf.Max(1, particles.main.maxParticles);
            if (buffer == null || buffer.Length != capacity) buffer = new ParticleSystem.Particle[capacity];
        }

        void ClipParticles(ParticleSystem system, ref ParticleSystem.Particle[] buffer, GuardianBiomeZone zone,
            float minimumY, GuardianBiomeZone excludedZone = null)
        {
            if (!system || system.particleCount == 0) return;
            EnsureBuffer(system, ref buffer);
            int count = system.GetParticles(buffer);
            bool droplets = system == rain;
            if (droplets) UpdateRainCover(minimumY);
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                Vector3 position = buffer[i].position;
                if (position.y < minimumY || !zone.ContainsHorizontal(position)
                    || (excludedZone && excludedZone.ContainsHorizontal(position))
                    || (droplets && UnderCover(position)))
                { buffer[i].remainingLifetime = -1f; changed = true; }
            }
            if (changed) system.SetParticles(buffer, count);
        }

        void OnDisable()
        {
            activeForestZone = null;
            if (forestLeaves) forestLeaves.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            StopAndClear(rain);
            StopAndClear(groundMist);
            RainIntensity = 0f;
            CurrentBiome = GuardianBiome.Forest;
            IsSheltered = false;
            CurrentAreaName = "Bosque del umbral";
            if (initialized && stormFill) stormFill.intensity = stormIntensity;
        }
    }
}
