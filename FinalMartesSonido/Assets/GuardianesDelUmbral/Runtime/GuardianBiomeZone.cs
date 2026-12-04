using UnityEngine;

namespace GuardianesDelUmbral
{
    public enum GuardianBiome { Forest, Crypt, RainSanctuary }

    /// <summary>Editable spatial information only. No audio or middleware calls.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class GuardianBiomeZone : MonoBehaviour
    {
        public GuardianBiome biome = GuardianBiome.Forest;
        public string displayName = "Bosque del umbral";
        public BoxCollider volume;
        [Tooltip("When volumes overlap, the greater priority wins. Give the covered crypt the highest priority.")]
        public int priority;

        void Reset()
        {
            volume = GetComponent<BoxCollider>();
            volume.isTrigger = true;
        }

        void Awake()
        {
            if (!volume) volume = GetComponent<BoxCollider>();
        }

        public bool Contains(Vector3 worldPosition)
        {
            if (!isActiveAndEnabled || !volume || !volume.enabled) return false;
            Vector3 local = volume.transform.InverseTransformPoint(worldPosition) - volume.center;
            Vector3 half = volume.size * .5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        // Rain can start above a shallow gameplay volume, so only its footprint clips droplets.
        public bool ContainsHorizontal(Vector3 worldPosition)
        {
            if (!isActiveAndEnabled || !volume || !volume.enabled) return false;
            Vector3 local = volume.transform.InverseTransformPoint(worldPosition) - volume.center;
            Vector3 half = volume.size * .5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.z;
        }

        public Vector3 ClampHorizontal(Vector3 worldPosition)
            => ClampHorizontal(worldPosition, Vector2.zero);

        /// <param name="localHalfFootprint">Half-size of the emission footprint in this volume's local XZ axes.</param>
        public Vector3 ClampHorizontal(Vector3 worldPosition, Vector2 localHalfFootprint)
        {
            if (!volume) return worldPosition;
            Vector3 local = volume.transform.InverseTransformPoint(worldPosition);
            Vector3 half = volume.size * .5f;
            float availableX = Mathf.Max(0, half.x - Mathf.Abs(localHalfFootprint.x));
            float availableZ = Mathf.Max(0, half.z - Mathf.Abs(localHalfFootprint.y));
            local.x = Mathf.Clamp(local.x, volume.center.x - availableX, volume.center.x + availableX);
            local.z = Mathf.Clamp(local.z, volume.center.z - availableZ, volume.center.z + availableZ);
            return volume.transform.TransformPoint(local);
        }

        void OnDrawGizmosSelected()
        {
            var box = volume ? volume : GetComponent<BoxCollider>();
            if (!box) return;
            Matrix4x4 old = Gizmos.matrix;
            Gizmos.matrix = box.transform.localToWorldMatrix;
            Gizmos.color = biome == GuardianBiome.RainSanctuary ? new Color(.3f,.65f,1f,.9f)
                : biome == GuardianBiome.Crypt ? new Color(.75f,.52f,.3f,.9f) : new Color(.34f,.7f,.4f,.9f);
            Gizmos.DrawWireCube(box.center, box.size);
            Gizmos.matrix = old;
        }
    }
}
