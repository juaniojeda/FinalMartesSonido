using System;
using UnityEngine;

namespace GuardianesDelUmbral
{
    [DisallowMultipleComponent]
    public sealed class GuardianWindCue : MonoBehaviour
    {
        public GuardianPlatformCourse course;
        public Renderer[] runes = Array.Empty<Renderer>();
        public ParticleSystem gust;
        public Color calmColor = new Color(.22f, .68f, .74f, .62f);
        public Color warningColor = new Color(.95f, .52f, .12f, .68f);
        [Min(0)] public float unsafeEmission = 60f;
        [Range(0, 1)] public float emissionIntensity = .48f;
        public bool IsUnsafe { get; private set; }
        MaterialPropertyBlock block;

        void OnEnable() { block = new MaterialPropertyBlock(); UpdateColor(); }
        void Update() => UpdateColor();
        void OnDisable() { if (gust) gust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); }

        public void UpdateColor()
        {
            if (block == null) block = new MaterialPropertyBlock();
            IsUnsafe = course && course.IsReady && !course.IsComplete && !course.IsStormSafe;
            Color color = IsUnsafe ? warningColor : calmColor;
            float pulse = IsUnsafe ? .88f + .12f * Mathf.Sin(Time.time * 5f) : 1f;
            block.Clear(); block.SetColor("_UnlitColor", color);
            block.SetColor("_EmissiveColor", new Color(color.r, color.g, color.b) * emissionIntensity * pulse);
            foreach (var rune in runes) if (rune) rune.SetPropertyBlock(block);
            if (!gust) return;
            var emission = gust.emission; emission.rateOverTime = IsUnsafe ? unsafeEmission : 0;
            var main = gust.main; main.startColor = new Color(color.r, color.g, color.b, .32f);
            if (IsUnsafe && !gust.isPlaying) gust.Play(true);
            else if (!IsUnsafe && gust.isPlaying) gust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
