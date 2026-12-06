using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>The final doorway wakes with Elian's existing passage animation.</summary>
    [DisallowMultipleComponent]
    public sealed class GuardianGalaxyPortal : MonoBehaviour
    {
        public GuardianPassage passage;
        public Renderer galaxy;
        public Renderer[] rims = new Renderer[0];
        public Light portalLight;
        public ParticleSystem stardust;
        [Header("The journey ends with E; the galaxy always remains a physical boundary")]
        public GuardianInteractable exit;
        public BoxCollider boundary;
        MaterialPropertyBlock properties;
        static readonly int Activation = Shader.PropertyToID("_Activation");
        static readonly int Emission = Shader.PropertyToID("_EmissiveColor");

        void OnEnable() { properties = new MaterialPropertyBlock(); Refresh(); }
        void Update() => Refresh();

        public bool CanFinish(GuardianLevel level)
        {
            if (!level || level.Completed || level.FreedCount != 3 || !passage || !passage.IsOpen || !exit || !boundary || !level.player || !level.player.viewCamera)
                return false;
            Vector3 local = boundary.transform.InverseTransformPoint(level.player.transform.position);
            if (local.z > boundary.center.z - boundary.size.z * .5f + .1f) return false;
            Vector3 eye = level.player.viewCamera.transform.position;
            return Vector3.Distance(eye, boundary.ClosestPoint(eye)) <= level.interactionDistance + .12f;
        }

        public string ExitPrompt(GuardianLevel level)
        {
            if (!level || level.FreedCount < 3) return "Liberá a los tres guardianes";
            if (!passage || !passage.IsOpen) return "Esperá a que Elian abra el umbral";
            return CanFinish(level) ? "Entrar al portal y finalizar" : "Acercate al frente del portal";
        }

        void Refresh()
        {
            // This contact is deliberately independent of GuardianPassage's moving roots.
            // Walking, running and jumping can never complete the journey or cross the plane.
            if (boundary) { boundary.enabled = true; boundary.isTrigger = false; }
            if (properties == null) properties = new MaterialPropertyBlock();
            float opened = passage ? passage.OpenAmount : 0f;
            properties.Clear(); properties.SetFloat(Activation, opened);
            if (galaxy) galaxy.SetPropertyBlock(properties);
            float pulse = .94f + .06f * Mathf.Sin(Time.time * 1.6f);
            foreach (var rim in rims)
            {
                if (!rim || !rim.sharedMaterial) continue;
                properties.Clear();
                properties.SetColor(Emission, rim.sharedMaterial.GetColor(Emission) * Mathf.Lerp(.23f, 1f, opened) * pulse);
                rim.SetPropertyBlock(properties);
            }
            if (portalLight) portalLight.intensity = Mathf.Lerp(160f, 1500f, opened) * pulse;
            if (stardust)
            {
                var emission = stardust.emission; emission.rateOverTime = Mathf.Lerp(3f, 32f, opened);
                if (!stardust.isPlaying) stardust.Play();
            }
        }
    }
}
