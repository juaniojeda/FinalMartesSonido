using System;
using System.Collections;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>Moves an authored stone or tree obstruction. Audio is deliberately left to later Wwise authoring.</summary>
    [DisallowMultipleComponent]
    public sealed class GuardianPassage : MonoBehaviour
    {
        public Transform[] pieces = Array.Empty<Transform>();
        public Vector3[] openLocalPositions = Array.Empty<Vector3>();
        public Vector3[] openLocalEulerAngles = Array.Empty<Vector3>();
        public Collider[] passageColliders = Array.Empty<Collider>();
        [Min(.1f)] public float duration = 2.8f;
        public bool disableCollidersOnOpen = true;
        public bool IsOpen { get; private set; }
        public bool IsOpening { get; private set; }
        public float OpenAmount { get; private set; }

        Vector3[] homePositions;
        Quaternion[] homeRotations;
        bool[] colliderStates;
        int version;
        bool initialized;

        void Awake() => Initialize();

        void Initialize()
        {
            if (initialized) return;
            homePositions = new Vector3[pieces.Length]; homeRotations = new Quaternion[pieces.Length];
            for (int i = 0; i < pieces.Length; i++) if (pieces[i])
            { homePositions[i] = pieces[i].localPosition; homeRotations[i] = pieces[i].localRotation; }
            colliderStates = new bool[passageColliders.Length];
            for (int i = 0; i < passageColliders.Length; i++) colliderStates[i] = passageColliders[i] && passageColliders[i].enabled;
            initialized = true;
        }

        public IEnumerator OpenRoutine()
        {
            Initialize();
            if (IsOpen) yield break;
            if (IsOpening) { while (IsOpening) yield return null; yield break; }
            int run = version;
            IsOpening = true;
            float elapsed = 0;
            while (elapsed < duration && run == version)
            {
                elapsed += Time.deltaTime;
                OpenAmount = Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / Mathf.Max(.1f, duration)));
                Pose(OpenAmount); Physics.SyncTransforms(); yield return null;
            }
            if (run != version) yield break;
            OpenAmount = 1; Pose(1);
            if (disableCollidersOnOpen)
                foreach (var collider in passageColliders) if (collider) collider.enabled = false;
            Physics.SyncTransforms(); IsOpening = false; IsOpen = true;
        }

        void Pose(float amount)
        {
            for (int i = 0; i < pieces.Length; i++)
            {
                if (!pieces[i]) continue;
                Vector3 targetPosition = i < openLocalPositions.Length ? openLocalPositions[i] : homePositions[i];
                Quaternion targetRotation = i < openLocalEulerAngles.Length ? Quaternion.Euler(openLocalEulerAngles[i]) : homeRotations[i];
                pieces[i].localPosition = Vector3.Lerp(homePositions[i], targetPosition, amount);
                pieces[i].localRotation = Quaternion.Slerp(homeRotations[i], targetRotation, amount);
            }
        }

        public void ResetPassage()
        {
            Initialize(); version++; StopAllCoroutines();
            IsOpen = IsOpening = false; OpenAmount = 0; Pose(0);
            for (int i = 0; i < passageColliders.Length; i++) if (passageColliders[i]) passageColliders[i].enabled = colliderStates[i];
            Physics.SyncTransforms();
        }
    }
}
