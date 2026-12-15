using System;
using UnityEngine;

namespace GuardianesDelUmbral
{
    [DisallowMultipleComponent]
    public sealed class GuardianTorchAmbience : MonoBehaviour
    {
        const string FireEvent = "Play_Antorcha_Ambiental";
        const string TorchLife = "Vida_Antorcha";
        // The Wwise attenuation ends at 12 m. Start before it becomes audible.
        const float StartDistance = 13.5f;
        const float StopDistance = 15f;
        const float CheckInterval = .18f;

        [SerializeField] Transform listener;
        [SerializeField] Transform[] flames = Array.Empty<Transform>();

        uint[] playingIds;
        float nextCheck;

        void Awake() => playingIds = new uint[flames.Length];

        void OnEnable() => nextCheck = 0f;

        void LateUpdate()
        {
            if (!AkSoundEngine.IsInitialized())
            {
                Array.Clear(playingIds, 0, playingIds.Length);
                return;
            }

            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckInterval;
            for (int i = 0; i < flames.Length; i++)
            {
                Transform flame = flames[i];
                bool playing = playingIds[i] != AkSoundEngine.AK_INVALID_PLAYING_ID;
                float distance = playing ? StopDistance : StartDistance;
                bool nearby = listener && flame && flame.gameObject.activeInHierarchy
                    && (flame.position - listener.position).sqrMagnitude <= distance * distance;
                if (nearby && !playing) StartFire(i, flame);
                else if (!nearby && playing) StopFire(i);
            }
        }

        void StartFire(int index, Transform flame)
        {
            GameObject emitter = flame.gameObject;
            if (!emitter.TryGetComponent<AkGameObj>(out _)) emitter.AddComponent<AkGameObj>();
            AkSoundEngine.SetObjectPosition(emitter, flame);
            AkSoundEngine.SetRTPCValue(TorchLife, 100f, emitter);
            uint id = AkSoundEngine.PostEvent(FireEvent, emitter);
            playingIds[index] = id;
            if (id == AkSoundEngine.AK_INVALID_PLAYING_ID) return;

            // Offset each loop so neighboring flames do not play in sync.
            float offset = .16f + (index % 11) * .053f;
            AkSoundEngine.SeekOnEvent(FireEvent, emitter, offset, false, id);
        }

        void StopFire(int index)
        {
            AkSoundEngine.StopPlayingID(playingIds[index], 180);
            playingIds[index] = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void OnDisable()
        {
            if (playingIds == null) return;
            if (AkSoundEngine.IsInitialized())
                for (int i = 0; i < playingIds.Length; i++)
                    if (playingIds[i] != AkSoundEngine.AK_INVALID_PLAYING_ID)
                        StopFire(i);
            Array.Clear(playingIds, 0, playingIds.Length);
        }
    }
}
