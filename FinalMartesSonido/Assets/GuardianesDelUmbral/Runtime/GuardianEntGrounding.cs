using UnityEngine;

namespace GuardianesDelUmbral
{
    // Settles only the model child; GuardianLevel remains responsible for the floating parent anchor.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public sealed class GuardianEntGrounding : MonoBehaviour
    {
        public Transform footAnchor;
        [Min(.1f)] public float maximumCorrection = 2f;
        public bool HasSettled { get; private set; }
        public float AppliedOffset { get; private set; }

        Animator animator;
        AnimatorCullingMode previousCulling;
        bool cullingOverridden;
        int attempts;

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            attempts = 0;
            HasSettled = false;
            AppliedOffset = 0f;
            animator = GetComponent<Animator>();
            if (animator)
            {
                previousCulling = animator.cullingMode;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                cullingOverridden = true;
            }
        }

        void LateUpdate()
        {
            // Animator evaluates before LateUpdate, including offscreen characters on this first frame.
            if (!footAnchor) footAnchor = transform.parent;
            if (!footAnchor) { Finish(); return; }
            attempts++;
            if (animator && animator.enabled && !animator.isInitialized && attempts < 8) return;
            if (!TryGetFoot(out float currentFoot))
            {
                if (attempts < 8) return;
                Debug.LogWarning("Ent sin malla para ajustar apoyo: " + name, this);
                Finish();
                return;
            }
            float offset = footAnchor.position.y - currentFoot;
            if (float.IsNaN(offset) || float.IsInfinity(offset) || Mathf.Abs(offset) > maximumCorrection)
            {
                Debug.LogWarning("Ajuste de apoyo Ent fuera de rango: " + name + "; meshMinY=" + currentFoot
                    + "; anchorY=" + footAnchor.position.y + "; delta=" + offset, this);
                Finish();
                return;
            }
            transform.position += Vector3.up * offset;
            AppliedOffset = offset;
            HasSettled = true;
            Debug.Log("Ent apoyado: " + name + "; meshMinY=" + currentFoot.ToString("F4")
                + "; anchorY=" + footAnchor.position.y.ToString("F4") + "; delta=" + offset.ToString("F4"), this);
            Finish();
        }

        bool TryGetFoot(out float minimum)
        {
            minimum = float.PositiveInfinity;
            var scratch = new Mesh();
            bool found = false;
            try
            {
                foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                {
                    if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    Bounds bounds;
                    if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh)
                    {
                        scratch.Clear();
                        skinned.BakeMesh(scratch, false);
                        if (scratch.vertexCount == 0) continue;
                        bounds = scratch.bounds;
                    }
                    else if (renderer is MeshRenderer)
                    {
                        var filter = renderer.GetComponent<MeshFilter>();
                        if (!filter || !filter.sharedMesh) continue;
                        bounds = filter.sharedMesh.bounds;
                    }
                    else continue;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 local = bounds.center + Vector3.Scale(bounds.extents,
                            new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                        minimum = Mathf.Min(minimum, renderer.transform.TransformPoint(local).y);
                    }
                    found = true;
                }
            }
            finally { Destroy(scratch); }
            return found;
        }

        void Finish()
        {
            RestoreCulling();
            enabled = false;
        }

        void OnDisable() { RestoreCulling(); }

        void RestoreCulling()
        {
            if (animator && cullingOverridden) animator.cullingMode = previousCulling;
            cullingOverridden = false;
        }
    }
}
