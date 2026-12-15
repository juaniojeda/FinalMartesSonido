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
        const string RainGroup = "Lluvia";

        [SerializeField] GuardianFlameTrial rainShelters;

        RainBiomeController weather;
        GuardianBiome? activeBiome;
        bool? rainSheltered;
        uint playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;

        void Awake() => weather = GetComponent<RainBiomeController>();

        void LateUpdate()
        {
            if (!weather.isActiveAndEnabled || !weather.player)
            {
                StopAmbience();
                return;
            }

            if (!AkSoundEngine.IsInitialized()) return;

            GuardianBiome biome = weather.CurrentBiome;
            bool inRain = biome == GuardianBiome.RainSanctuary;
            if (inRain || rainSheltered == true)
                SetRainShelter(inRain && rainShelters && rainShelters.ShelteredAt(weather.player.transform.position));

            if (activeBiome == biome) return;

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

        void SetRainShelter(bool sheltered)
        {
            if (rainSheltered == sheltered) return;
            AkSoundEngine.SetState(RainGroup, sheltered ? "Cerrado" : "Abierto");
            rainSheltered = sheltered;
        }

        void OnDisable() => StopAmbience();

        void StopAmbience()
        {
            if (!activeBiome.HasValue && !rainSheltered.HasValue) return;

            if (AkSoundEngine.IsInitialized())
            {
                if (playingId != AkSoundEngine.AK_INVALID_PLAYING_ID)
                    AkSoundEngine.StopPlayingID(playingId);
                if (activeBiome == GuardianBiome.Crypt)
                    AkSoundEngine.SetState(EnclosureGroup, "Exterior");
                if (rainSheltered == true) SetRainShelter(false);
            }

            playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
            activeBiome = null;
            rainSheltered = null;
        }
    }
}
