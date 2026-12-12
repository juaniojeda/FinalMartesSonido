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

        Mesh surfaceMesh;
        Material surfaceMaterial;
        readonly Collider[] contacts = new Collider[32];

        void Awake()
        {
            if (!lavaRenderer || !lavaRenderer.sharedMaterial || !lavaRenderer.TryGetComponent(out MeshFilter filter)) return;
            var shader = Resources.Load<Shader>("GuardianMagma");
            var crust = lavaRenderer.sharedMaterial.GetTexture("_UnlitColorMap");
            if (!shader || !shader.isSupported || !crust) return; // Leave the original quad and material intact.

            surfaceMaterial = new Material(shader) { name = "Magma del bosque" };
            surfaceMaterial.mainTexture = crust;
            surfaceMaterial.mainTextureScale = textureTiling;
            surfaceMaterial.SetFloat("_DecodeHeat", crust.isDataSRGB && QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f : 0f);
            surfaceMesh = CreateSurfaceMesh();
            filter.sharedMesh = surfaceMesh;
            lavaRenderer.sharedMaterial = surfaceMaterial;
        }

        // Subdivide the original XY quad. Its transform defines the footprint, independently of the trigger.
        static Mesh CreateSurfaceMesh()
        {
            const int columns = 112, rows = 136, stride = columns + 1;
            var vertices = new Vector3[stride * (rows + 1)];
            var uv = new Vector2[vertices.Length];
            var indices = new int[columns * rows * 6];
            int index = 0;
            for (int y = 0; y <= rows; y++)
            for (int x = 0; x <= columns; x++)
            {
                int i = y * stride + x;
                uv[i] = new Vector2((float)x / columns, (float)y / rows);
                vertices[i] = new Vector3(uv[i].x - .5f, uv[i].y - .5f, 0f);
                if (x == columns || y == rows) continue;
                indices[index++] = i;
                indices[index++] = i + stride;
                indices[index++] = i + 1;
                indices[index++] = i + 1;
                indices[index++] = i + stride;
                indices[index++] = i + stride + 1;
            }
            var mesh = new Mesh
            {
                name = "Ondulaciones de magma",
                vertices = vertices, uv = uv, triangles = indices,
                bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, .12f))
            };
            mesh.UploadMeshData(true);
            return mesh;
        }

        void OnDestroy()
        {
            if (surfaceMesh) Destroy(surfaceMesh);
            if (surfaceMaterial) Destroy(surfaceMaterial);
        }

        void Update()
        {
            bool burning = IsBurning;
            if (lavaVolume) lavaVolume.enabled = burning;
            if (surfaceAndEmbers && surfaceAndEmbers.activeSelf != burning) surfaceAndEmbers.SetActive(burning);
            if (!burning) return;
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
