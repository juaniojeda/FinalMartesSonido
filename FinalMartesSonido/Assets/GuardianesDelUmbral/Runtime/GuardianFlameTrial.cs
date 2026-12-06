using System;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>Protect a carried torch and deliberately light each sheltered brazier in order.</summary>
    public sealed class GuardianFlameTrial : GuardianTrial
    {
        public enum WindPhase { Calm, Warning, Gust }
        public GuardianFlameParkour parkour;
        public GuardianInteractable[] braziers = Array.Empty<GuardianInteractable>();
        public GameObject[] brazierFlames = Array.Empty<GameObject>();
        public Transform[] shelterAnchors = Array.Empty<Transform>();
        public Vector3[] shelterSizes = Array.Empty<Vector3>();
        public Transform finalShelterAnchor;
        public Vector3 finalShelterSize = new Vector3(4.2f, 3.5f, 4.2f);
        public GameObject finalShelterVisual;
        public Transform carriedFlame;
        public GameObject carriedFireVisual;
        public Light carriedLight;
        public Renderer[] carriedRenderers = Array.Empty<Renderer>();
        public ParticleSystem[] carriedParticles = Array.Empty<ParticleSystem>();
        public ParticleSystem windParticles;
        public Renderer[] windRunes = Array.Empty<Renderer>();
        [Min(.5f)] public float calmSeconds = 4.5f, warningSeconds = 1.8f, gustSeconds = 4.5f;
        [Min(.01f)] public float exposedDrain = .38f, shelteredRecovery = .55f;
        [Min(.1f)] public float checkpointSeconds = .8f;
        [Min(.5f)] public float checkpointDistance = 1.85f;
        public override bool IsActive => active;
        public override bool IsComplete => complete;
        public bool IsCarrying { get; private set; }
        public float Charge { get; private set; }
        public int CheckpointIndex { get; private set; }
        public int CheckpointCount => Mathf.Max(0, braziers.Length - 2);
        public int AltarIndex => braziers.Length - 1;
        public WindPhase Phase { get; private set; }
        public bool IsSheltered { get; private set; }
        public bool FinalShelterActive => active && CheckpointIndex >= CheckpointCount;
        public float WindStrength { get; private set; }
        public float CheckpointProgress => Mathf.Clamp01(checkpointTime / Mathf.Max(.1f, checkpointSeconds));
        public int ExtinctionCount { get; private set; }
        public GuardianInteractable ActiveSource => braziers.Length > CheckpointIndex ? braziers[CheckpointIndex] : null;
        public GuardianInteractable CurrentTarget => braziers.Length > CheckpointIndex + 1 ? braziers[CheckpointIndex + 1] : null;
        public override Transform GuideTarget
        {
            get
            {
                if (!active || complete) return encounter && encounter.guardian ? encounter.guardian.transform : null;
                if (!IsCarrying)
                {
                    if (parkour && !parkour.HasStarted && parkour.EntryGuideTarget) return parkour.EntryGuideTarget;
                    return ActiveSource ? ActiveSource.transform : null;
                }
                return parkour && parkour.GuideTarget ? parkour.GuideTarget : (CurrentTarget ? CurrentTarget.transform : null);
            }
        }
        public override string Objective => complete ? "Liberar a Elian." : !IsCarrying ? "Encender la antorcha."
            : CheckpointIndex >= CheckpointCount ? "Encender el altar." : "Encender el siguiente brasero · E.";
        public override string ProgressLabel => complete ? "El altar vuelve a arder" : !active ? "La última llama"
            : "Fuegos " + CheckpointIndex + "/" + (CheckpointCount + 1) + (IsCarrying ? IsSheltered ? " · A cubierto" : " · A la intemperie" : " · Antorcha apagada");

        bool active, complete, initialized;
        float clock, checkpointTime, torchLightIntensity;
        MaterialPropertyBlock block;
        float[] particleRates;
        Vector3 fireScale = Vector3.one;

        void Awake() { Initialize(); ResetTrial(); }
        void Initialize()
        {
            if (initialized) return;
            block = new MaterialPropertyBlock();
            particleRates = new float[carriedParticles.Length];
            for (int i = 0; i < carriedParticles.Length; i++)
                if (carriedParticles[i]) particleRates[i] = carriedParticles[i].emission.rateOverTimeMultiplier;
            if (carriedFireVisual) fireScale = carriedFireVisual.transform.localScale;
            if (carriedLight) torchLightIntensity = carriedLight.intensity;
            initialized = true;
        }
        public override void BeginTrial()
        {
            Initialize(); if (active || complete) return;
            active = true; clock = 0; Charge = 1; Phase = WindPhase.Calm; CheckpointIndex = 0; checkpointTime = 0;
            level.SetTrialProgress(stage, 0);
            if (parkour) parkour.ResetRoute();
            level.ShowNotice("Saltá entre las piedras y encendé los tres fuegos con E.", 5f);
            RefreshVisuals();
        }
        public override void ResetTrial()
        {
            Initialize(); active = complete = IsCarrying = IsSheltered = false;
            Charge = 1; CheckpointIndex = 0; checkpointTime = clock = 0;
            Phase = WindPhase.Calm; WindStrength = 0; ExtinctionCount = 0;
            if (parkour) parkour.ResetRoute();
            if (encounter && encounter.actor) encounter.actor.SetProtectingFlame(false);
            if (level) level.SetTrialProgress(stage, 0);
            RefreshVisuals();
        }
        public override void RetireTrial()
        {
            active = false; IsCarrying = false;
            if (windParticles) windParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            RefreshVisuals();
        }
        void Update()
        {
            if (!active || complete || !level || !level.player || level.Stage != stage || level.IsIntroducingGuardian || level.IsReleasingGuardian) return;
            if (level.player.CanControl) Step(Time.deltaTime, level.player.transform.position);
        }
        void LateUpdate()
        {
            if (!carriedFlame || !active || complete || !level || !level.player || !level.player.viewCamera) return;
            var eye = level.player.viewCamera.transform;
            // The shaft stays solid and at hand height; only the actual fire weakens in the rain.
            float sway = Mathf.Sin(Time.time * 2.2f) * .008f;
            carriedFlame.SetPositionAndRotation(eye.TransformPoint(new Vector3(.36f + sway, -.73f, .78f)),
                eye.rotation * Quaternion.Euler(-6, 0, -12));
        }
        // Used by both Update and the deterministic regression fixture.
        public void Step(float deltaTime, Vector3 playerPosition)
        {
            if (!active || complete || deltaTime <= 0) return;
            float remaining = deltaTime;
            while (remaining > 0)
            {
                float dt = Mathf.Min(.05f, remaining); remaining -= dt;
                float cycle = Mathf.Max(.5f, calmSeconds) + Mathf.Max(.5f, warningSeconds) + Mathf.Max(.5f, gustSeconds);
                clock = Mathf.Repeat(clock + dt, cycle);
                Phase = clock < calmSeconds ? WindPhase.Calm : clock < calmSeconds + warningSeconds ? WindPhase.Warning : WindPhase.Gust;
                WindStrength = Phase == WindPhase.Gust ? 1 : Phase == WindPhase.Warning ? Mathf.InverseLerp(calmSeconds, calmSeconds + warningSeconds, clock) * .65f : .08f;
                IsSheltered = ShelteredAt(playerPosition);
                if (!IsCarrying) continue;
                if (IsSheltered) Charge = Mathf.Min(1, Charge + shelteredRecovery * dt);
                else if (Phase == WindPhase.Gust) Charge = Mathf.Max(0, Charge - exposedDrain * dt);
                if (Charge <= 0) { Extinguish(); continue; }
                // Standing nearby prepares the flame; only an explicit interaction ignites a brazier.
                if (CurrentTarget && IsSheltered && Near(playerPosition, CurrentTarget)
                    && (!parkour || parkour.CanUseBrazier(CheckpointIndex + 1)))
                    checkpointTime = Mathf.Min(checkpointSeconds, checkpointTime + dt);
                else checkpointTime = 0;
            }
            RefreshVisuals();
        }
        public bool ShelteredAt(Vector3 position)
        {
            for (int i = 0; i < shelterAnchors.Length && i < shelterSizes.Length; i++)
                if (Contains(shelterAnchors[i], shelterSizes[i], position)) return true;
            return Contains(finalShelterAnchor, finalShelterSize, position);
        }
        static bool Contains(Transform anchor, Vector3 size, Vector3 position)
        {
            if (!anchor) return false;
            var p = anchor.InverseTransformPoint(position + Vector3.up * .9f);
            return Mathf.Abs(p.x) <= size.x * .5f && p.y >= -.1f && p.y <= size.y && Mathf.Abs(p.z) <= size.z * .5f;
        }
        bool Near(Vector3 position, GuardianInteractable item)
        {
            if (!item) return false;
            Vector3 delta = item.transform.position - position;
            return new Vector2(delta.x, delta.z).magnitude <= checkpointDistance && Mathf.Abs(delta.y) <= 2.6f;
        }
        public void ReturnToSafeBrazier()
        {
            IsCarrying = false; Charge = 0; checkpointTime = 0; clock = 0;
            Phase = WindPhase.Calm; WindStrength = 0;
            RefreshVisuals();
        }
        void Extinguish()
        {
            IsCarrying = false; Charge = 0; checkpointTime = 0; ExtinctionCount++;
            level.ShowNotice("Se apagó la antorcha. Volvé al último brasero encendido.", 4f);
        }
        void LightCheckpoint()
        {
            CheckpointIndex++; checkpointTime = 0; Charge = 1;
            // GuardianLevel reserves progress 3 for completion at the altar, even with more braziers.
            level.SetTrialProgress(stage, Mathf.Min(2, CheckpointIndex));
            if (CheckpointIndex >= CheckpointCount)
            {
                if (encounter && encounter.actor) encounter.actor.SetProtectingFlame(true);
                level.ShowNotice("Todos los braseros arden. Falta encender el altar.", 3.5f);
            }
            else level.ShowNotice("Brasero " + CheckpointIndex + " / " + CheckpointCount + " encendido.", 2.5f);
        }
        public override bool TryInteract(GuardianInteractable item)
        {
            if (!item || item.kind != InteractionKind.Trial || item.stage != stage || Array.IndexOf(braziers, item) < 0) return false;
            if (!active || complete || !level || !level.player || !Near(level.player.transform.position, item)) return true;
            int index = Array.IndexOf(braziers, item);
            if (parkour && !parkour.CanUseBrazier(index))
            { level.ShowNotice("Subí al refugio siguiendo las piedras.", 2f); return true; }
            if (!IsCarrying && index == CheckpointIndex)
            {
                IsCarrying = true; Charge = 1; checkpointTime = 0;
                if (parkour) parkour.BeginRoute();
                if (CheckpointIndex == 0 && ExtinctionCount == 0) clock = Mathf.Max(0, calmSeconds - 2f);
                RefreshVisuals();
                foreach (var ps in carriedParticles) if (ps) { ps.Clear(true); ps.Play(true); }
                return true;
            }
            if (!IsCarrying || index != CheckpointIndex + 1) return true;
            if (!ShelteredAt(level.player.transform.position) || CheckpointProgress < .999f)
            { level.ShowNotice("Resguardá un momento la llama junto al brasero.", 2f); return true; }
            if (index == AltarIndex)
            {
                complete = true; IsCarrying = false; Charge = 1; checkpointTime = 0;
                level.SetTrialProgress(stage, 3);
                level.ShowNotice("El altar vuelve a arder. Elian recuperó su fuerza.", 4f);
            }
            else LightCheckpoint();
            RefreshVisuals(); return true;
        }
        public override bool ShowsInteractionKey(GuardianInteractable item)
        {
            if (!active || complete || !item) return false;
            if (parkour && !parkour.CanUseBrazier(Array.IndexOf(braziers, item))) return false;
            int index = Array.IndexOf(braziers, item);
            return !IsCarrying ? index == CheckpointIndex : index == CheckpointIndex + 1 && CheckpointProgress >= .999f;
        }
        public override string Prompt(GuardianInteractable item)
        {
            if (!item) return "";
            int index = Array.IndexOf(braziers, item);
            if (index < 0) return "";
            if (complete) return "El altar está encendido";
            if (!active) return "Hablar con Elian";
            if (!IsCarrying) return index == CheckpointIndex ? "Encender la antorcha" : "Volver al último brasero encendido";
            if (index <= CheckpointIndex) return "Brasero encendido";
            if (index != CheckpointIndex + 1) return "Primero encender el brasero anterior";
            if (CheckpointProgress < .999f) return "Resguardar la llama · " + Mathf.CeilToInt(CheckpointProgress * 100) + "%";
            return index == AltarIndex ? "Encender el altar" : "Encender el brasero";
        }
        void RefreshVisuals()
        {
            if (carriedFlame) carriedFlame.gameObject.SetActive(active && !complete);
            if (carriedFireVisual)
            {
                carriedFireVisual.SetActive(active && IsCarrying && !complete);
                carriedFireVisual.transform.localScale = fireScale * (.45f + Charge * .55f);
            }
            if (carriedLight) { carriedLight.enabled = active && IsCarrying && !complete; carriedLight.intensity = torchLightIntensity * Charge; }
            for (int i = 0; i < brazierFlames.Length; i++) if (brazierFlames[i])
                brazierFlames[i].SetActive((active || complete) && (complete || i <= CheckpointIndex));
            // A physical stone roof is persistent scenery, not a summoned wire canopy.
            if (finalShelterVisual) finalShelterVisual.SetActive(true);
            if (block == null) return;
            for (int i = 0; i < carriedParticles.Length; i++) if (carriedParticles[i])
            { var e = carriedParticles[i].emission; e.rateOverTimeMultiplier = particleRates[i] * (.25f + Charge * .75f); }
            if (windParticles)
            {
                var e = windParticles.emission; e.rateOverTime = active && !complete ? (Phase == WindPhase.Gust ? 65 : Phase == WindPhase.Warning ? 20 : 2) : 0;
                if (active && !complete && !windParticles.isPlaying) windParticles.Play();
                if ((!active || complete) && windParticles.isPlaying) windParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            Color windColor = Phase == WindPhase.Calm ? new Color(.32f, .62f, .66f) : Phase == WindPhase.Warning ? new Color(.9f, .47f, .12f) : new Color(.78f, .33f, .12f);
            block.Clear(); block.SetColor("_UnlitColor", windColor); block.SetColor("_EmissiveColor", windColor * (active ? .3f + WindStrength * .35f : .1f));
            foreach (var r in windRunes) if (r) r.SetPropertyBlock(block);
        }
    }
}
