using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace GuardianesDelUmbral
{
    [VolumeComponentMenu("Sky/Noche del Concilio")]
    [SupportedOnRenderPipeline(typeof(HDRenderPipelineAsset))]
    [SkyUniqueID(GuardianNightSky.Id)]
    public sealed class GuardianNightSky : SkySettings
    {
        public const int Id = 721406;
        public override System.Type GetSkyRendererType() => typeof(GuardianNightRenderer);
    }

    public sealed class GuardianNightRenderer : SkyRenderer
    {
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        static readonly int ViewMatrix = Shader.PropertyToID("_PixelCoordToViewDirWS");
        static readonly int Intensity = Shader.PropertyToID("_SkyIntensity");
        Material stars;

        public override void Build()
        {
            SupportDynamicSunLight = false;
            stars = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("GuardianNightSky"));
        }

        public override void Cleanup() => CoreUtils.Destroy(stars);

        public override void RenderSky(BuiltinSkyParameters sky, bool renderForCubemap, bool renderSunDisk)
        {
            properties.SetMatrix(ViewMatrix, sky.pixelCoordToViewDirMatrix);
            properties.SetFloat(Intensity, GetSkyIntensity(sky.skySettings, sky.debugSettings));
            CoreUtils.DrawFullScreen(sky.commandBuffer, stars, properties, renderForCubemap ? 0 : 1);
        }
    }

    // Each council gets its own volume. The forest and the editor keep their original profiles.
    public sealed class CouncilNight : System.IDisposable
    {
        readonly Volume volume;
        readonly VolumeProfile profile;
        readonly List<(Light lamp, Color color, float lux)> daylight = new();

        public CouncilNight(Transform parent)
        {
            var sky = new GameObject("Noche del Concilio") { hideFlags = HideFlags.HideAndDontSave };
            sky.transform.SetParent(parent, false);
            volume = sky.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100;
            profile = volume.profile;
            var environment = profile.Add<VisualEnvironment>();
            environment.skyType.Override(GuardianNightSky.Id);
            environment.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            environment.cloudType.Override(0);
            profile.Add<Fog>().enabled.Override(false);
            var stars = profile.Add<GuardianNightSky>();
            stars.skyIntensityMode.Override(SkyIntensityMode.Multiplier);
            stars.multiplier.Override(2350); // Matches the player's fixed exposure of 11.2 EV.
        }

        public void DimForest(Scene forest)
        {
            foreach (var sun in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (sun.gameObject.scene != forest || sun.type != LightType.Directional || !sun.enabled) continue;
                daylight.Add((sun, sun.color, sun.intensity));
                Moonlight(sun);
            }
        }

        public static void Moonlight(Light sun)
        {
            bool key = sun.shadows != LightShadows.None;
            sun.color = key ? new Color(.49f, .67f, 1f) : new Color(.39f, .52f, 1f);
            sun.intensity = key ? 3100 : 650;
        }

        public void Dispose()
        {
            foreach (var (lamp, color, lux) in daylight)
            {
                if (!lamp) continue;
                lamp.color = color;
                lamp.intensity = lux;
            }
            if (volume)
            {
                volume.enabled = false;
                CoreUtils.Destroy(volume.gameObject);
            }
            if (profile)
            {
                foreach (var settings in profile.components) CoreUtils.Destroy(settings);
                CoreUtils.Destroy(profile);
            }
        }
    }
}
