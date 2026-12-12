using UnityEngine;

namespace GuardianesDelUmbral
{
    // One small, live background per menu. Both UI Toolkit and IMGUI render
    // their own label and border over it, without changing the button's bounds.
    internal sealed class GuardianButtonWaves
    {
        static readonly int Age = Shader.PropertyToID("_Age");
        static readonly int Framed = Shader.PropertyToID("_Framed");
        Material material;
        RenderTexture texture;
        float started;
        bool playing;
        public RenderTexture Texture => texture;

        public void Stop() => playing = false;

        public void Tick(bool framed)
        {
            if (!material)
            {
                var shader = Resources.Load<Shader>("GuardianUI/UmbralWaves");
                if (!shader || !shader.isSupported) return;
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                texture = new RenderTexture(640, 128, 0, RenderTextureFormat.ARGB32)
                {
                    name = "Ondas del Umbral",
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
            }
            if (!playing)
            {
                started = Time.unscaledTime;
                playing = true;
            }
            material.SetFloat(Age, Time.unscaledTime - started + .025f);
            material.SetFloat(Framed, framed ? 1f : 0f);
            var previous = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = texture.sRGB;
                Graphics.Blit(null, texture, material);
            }
            finally
            {
                GL.sRGBWrite = srgb;
                RenderTexture.active = previous;
            }
        }

        public void Dispose()
        {
            Stop();
            if (texture) Object.Destroy(texture);
            if (material) Object.Destroy(material);
        }
    }
}
