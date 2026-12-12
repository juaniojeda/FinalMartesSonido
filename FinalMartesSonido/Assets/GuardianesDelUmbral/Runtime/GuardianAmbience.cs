using UnityEngine;

namespace GuardianesDelUmbral
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RainBiomeController), typeof(AkGameObj), typeof(AkBank))]
    public sealed class GuardianAmbience : MonoBehaviour
    {
        const string AmbienceEvent = "Play_Ambientes_Switch";
        const string AmbienceGroup = "Ambientes";
        const string EnclosureGroup = "Recinto";

        RainBiomeController weather;
        GuardianBiome? activeBiome;
        uint playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;

        void Awake() => weather = GetComponent<RainBiomeController>();

        void LateUpdate()
        {
            if (!weather.isActiveAndEnabled || !weather.player)
            {
                StopAmbience();
                return;
            }

            GuardianBiome biome = weather.CurrentBiome;
            if (activeBiome == biome || !AkSoundEngine.IsInitialized()) return;

            string ambience = biome switch
            {
                GuardianBiome.Crypt => "Ambiente2",
                GuardianBiome.RainSanctuary => "Ambiente3",
                _ => "Ambiente1"
            };
            string enclosure = biome == GuardianBiome.Crypt ? "Interior" : "Exterior";

            if (AkSoundEngine.SetState(EnclosureGroup, enclosure) != AKRESULT.AK_Success
                || AkSoundEngine.SetSwitch(AmbienceGroup, ambience, gameObject) != AKRESULT.AK_Success)
                return;

            if (playingId == AkSoundEngine.AK_INVALID_PLAYING_ID)
                playingId = AkSoundEngine.PostEvent(AmbienceEvent, gameObject);

            activeBiome = biome;
        }

        void OnDisable() => StopAmbience();

        void StopAmbience()
        {
            if (!activeBiome.HasValue) return;

            if (AkSoundEngine.IsInitialized())
            {
                if (playingId != AkSoundEngine.AK_INVALID_PLAYING_ID)
                    AkSoundEngine.StopPlayingID(playingId);
                if (activeBiome == GuardianBiome.Crypt)
                    AkSoundEngine.SetState(EnclosureGroup, "Exterior");
            }

            playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
            activeBiome = null;
        }
    }
}
