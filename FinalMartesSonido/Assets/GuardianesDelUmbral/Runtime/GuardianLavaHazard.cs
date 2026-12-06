using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>The visible lava and the damaging volume share one authored footprint.</summary>
    [DefaultExecutionOrder(250)]
    public sealed class GuardianLavaHazard : MonoBehaviour
    {
        public GuardianPlatformCourse course;
        public BoxCollider lavaVolume;
        public GameObject surfaceAndEmbers;
        public Renderer lavaRenderer;
        public Vector2 textureTiling = new Vector2(5, 7);
        public bool IsBurning => course && course.level && course.level.Stage == course.stage
            && course.IsReady && (!course.encounter || !course.encounter.IsRetired)
            && !course.level.IsReleasingGuardian;

        MaterialPropertyBlock block;
        readonly Collider[] contacts = new Collider[32];

        void Update()
        {
            bool burning = IsBurning;
            if (lavaVolume) lavaVolume.enabled = burning;
            if (surfaceAndEmbers && surfaceAndEmbers.activeSelf != burning) surfaceAndEmbers.SetActive(burning);
            if (!burning) return;
            if (lavaRenderer)
            {
                if (block == null) block = new MaterialPropertyBlock();
                lavaRenderer.GetPropertyBlock(block);
                block.SetVector("_UnlitColorMap_ST", new Vector4(textureTiling.x, textureTiling.y,
                    Time.time * .006f, Time.time * -.009f));
                block.SetVector("_EmissiveColorMap_ST", new Vector4(textureTiling.x, textureTiling.y,
                    Time.time * .006f, Time.time * -.009f));
                lavaRenderer.SetPropertyBlock(block);
            }
            if (IsTouchingPlayer()) course.RespawnFromLava(this);
        }

        public bool IsTouchingPlayer()
        {
            if (!IsBurning || !lavaVolume || !lavaVolume.enabled || !course.player) return false;
            var capsule = course.player.GetComponent<CharacterController>();
            if (!capsule || !capsule.enabled) return false;
            var t = capsule.transform;
            float scale = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
            float radius = capsule.radius * scale;
            float half = Mathf.Max(0, capsule.height * Mathf.Abs(t.lossyScale.y) * .5f - radius);
            Vector3 centre = t.TransformPoint(capsule.center);
            int count = Physics.OverlapCapsuleNonAlloc(centre - t.up * half, centre + t.up * half,
                radius, contacts, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++) if (contacts[i] == lavaVolume) return true;
            return false;
        }
    }
}
