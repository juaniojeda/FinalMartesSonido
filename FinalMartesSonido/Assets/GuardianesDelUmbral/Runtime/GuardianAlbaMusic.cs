using UnityEngine;

namespace GuardianesDelUmbral
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AkGameObj))]
    public sealed class GuardianAlbaMusic : MonoBehaviour
    {
        const string MusicBank = "SB_Music";
        const string PlayEvent = "Play_Music_Alba";
        const string StopEvent = "Stop_Music_Alba";

        [SerializeField] AkState altar;
        uint playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        bool ownsBankReference;

        void Start()
        {
            if (!AkSoundEngine.IsInitialized()) return;
            AkBankManager.LoadBank(MusicBank, false, false);
            ownsBankReference = true;
        }

        public void PlayAtAltar()
        {
            if (playingId != AkSoundEngine.AK_INVALID_PLAYING_ID || !ownsBankReference
                || !altar || !AkSoundEngine.IsInitialized()) return;

            altar.HandleEvent(gameObject);
            playingId = AkSoundEngine.PostEvent(PlayEvent, gameObject);
        }

        internal void StopAtDawn()
        {
            if (playingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.PostEvent(StopEvent, gameObject);
        }

        public void ResetPlayback()
        {
            if (playingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(playingId, 150);
            playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void OnDestroy()
        {
            ResetPlayback();
            if (ownsBankReference) AkBankManager.UnloadBank(MusicBank);
        }
    }
}
