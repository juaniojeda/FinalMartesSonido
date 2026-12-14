using UnityEngine;

namespace GuardianesDelUmbral
{
    public enum InteractionKind { Memory, Sequence, Guardian, Exit, Ward, Trial }

    public sealed class GuardianInteractable : MonoBehaviour
    {
        public InteractionKind kind;
        [Range(0, 3)] public int stage;
        public int order;
        public string displayName = "Vestigio";
        public Transform visual;
        public Light glow;
        public GameObject captivity;
        public Color dormantColor = new Color(1f, 0.51f, 0.16f);
        public Color resolvedColor = new Color(0.24f, 0.95f, 0.92f);
        [Min(0f)] public float resolvedEmissionIntensity = .7f;
        public bool Resolved { get; private set; }

        Renderer[] renderers;
        Collider[] colliders;
        bool[] rendererStates;
        bool[] colliderStates;
        MaterialPropertyBlock properties;
        Vector3 restPosition;
        Quaternion restRotation;
        float initialIntensity;
        bool initialLightEnabled;
        Color initialLightColor;
        bool initialCaptivityActive;

        void Awake()
        {
            if (!visual) visual = transform;
            renderers = visual.GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
            rendererStates = new bool[renderers.Length];
            colliderStates = new bool[colliders.Length];
            for (int i = 0; i < renderers.Length; i++) rendererStates[i] = renderers[i].enabled;
            for (int i = 0; i < colliders.Length; i++) colliderStates[i] = colliders[i].enabled;
            properties = new MaterialPropertyBlock();
            restPosition = visual.localPosition;
            restRotation = visual.localRotation;
            if (captivity) initialCaptivityActive = captivity.activeSelf;
            if (glow)
            {
                initialIntensity = glow.intensity;
                initialLightEnabled = glow.enabled;
                initialLightColor = glow.color;
            }
        }

        void Update()
        {
            if (!visual || Resolved || kind != InteractionKind.Memory) return;
            visual.localPosition = restPosition + Vector3.up * Mathf.Sin(Time.time * 1.6f + order) * 0.10f;
            visual.localRotation = restRotation * Quaternion.Euler(0f, Time.time * 24f, 0f);
        }

        public void SetResolved(bool resolved)
        {
            Resolved = resolved;
            if (captivity) captivity.SetActive(!resolved && initialCaptivityActive);
            if (renderers == null) return;
            bool hideInteractionVisual = resolved && (kind == InteractionKind.Memory || kind == InteractionKind.Sequence || kind == InteractionKind.Ward || kind == InteractionKind.Guardian);
            for (int i = 0; i < renderers.Length; i++)
            {
                var item = renderers[i];
                if (!item) continue;
                item.enabled = rendererStates[i] && !hideInteractionVisual;
                if (resolved && !hideInteractionVisual)
                {
                    item.GetPropertyBlock(properties);
                    properties.SetColor("_BaseColor", resolvedColor);
                    properties.SetColor("_Color", resolvedColor);
                    properties.SetColor("_UnlitColor", resolvedColor);
                    properties.SetColor("_EmissiveColor", resolvedColor * resolvedEmissionIntensity);
                    properties.SetColor("_EmissionColor", resolvedColor * resolvedEmissionIntensity);
                    item.SetPropertyBlock(properties);
                    properties.Clear();
                }
                else item.SetPropertyBlock(null);
            }
            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i]) colliders[i].enabled = colliderStates[i] && !(resolved && (kind == InteractionKind.Memory || kind == InteractionKind.Sequence || kind == InteractionKind.Ward));
            if (glow)
            {
                glow.enabled = initialLightEnabled && !hideInteractionVisual;
                glow.color = resolved ? resolvedColor : initialLightColor;
                glow.intensity = initialIntensity;
            }
            if (!resolved && visual)
            {
                visual.localPosition = restPosition;
                visual.localRotation = restRotation;
                // A restart can clear renderer overrides even when the ember was never collected.
                if (kind == InteractionKind.Memory && TryGetComponent<GuardianOrbVisual>(out var orb))
                    orb.ApplyEmberColors();
            }
        }
    }
}
