using System;
using UnityEngine;

namespace GuardianesDelUmbral
{
    // Play_Maullido targets a single Wwise Audio Input source. Pitch is authored in Wwise.
    internal static class LumbreVoice
    {
        const string EventName = "Play_Maullido";
        const uint AudioInputPluginId = 200; // AkPluginActivatorConstants.AkAudioInput = 0x00C80002.
        static uint playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPlaybackId() => playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;

        internal static bool Play(GameObject emitter, float[] samples, int sampleRate)
        {
            Stop();
            if (!emitter || !emitter.activeInHierarchy || samples == null || samples.Length == 0 ||
                sampleRate <= 0 || !AkSoundEngine.IsInitialized()) return false;

            // Older banks do not contain the optional voice. Retry on the next line if needed.
            uint count = 4;
            using var objects = new AkObjectInfoArray((int)count);
            var result = AkSoundEngine.QueryAudioObjectIDs(EventName, ref count, objects);
            if (count == 0 || (result != AKRESULT.AK_Success && result != AKRESULT.AK_PartialSuccess))
                return false;
            if (!AkSoundEngine.IsPluginRegistered(AkPluginType.AkPluginTypeSource,
                    AkSoundEngine.AKCOMPANYID_AUDIOKINETIC, AudioInputPluginId)) return false;

            // A direct council rehearsal can skip the forest's guide emitter setup.
            if (!emitter.TryGetComponent<AkGameObj>(out var source)) source = emitter.AddComponent<AkGameObj>();
            if (!source || !source.GameObjIsRegistered()) return false;
            AkSoundEngine.SetObjectPosition(emitter, emitter.transform);

            var take = new Take(samples, (uint)sampleRate);
            playingId = AkAudioInputManager.PostAudioInputEvent(EventName, emitter, take.Read, take.Format);
            return playingId != AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        internal static void Stop()
        {
            uint previous = playingId;
            playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
            if (previous != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(previous, 35);
        }

        // AkAudioInputManager holds the two delegates until AK_EndOfEvent. Each play has
        // its own PCM and cursor, including during the previous voice's short fade.
        sealed class Take
        {
            readonly float[] pcm;
            readonly uint sampleRate;
            int offset;

            internal Take(float[] samples, uint rate)
            {
                pcm = (float[])samples.Clone();
                sampleRate = rate;
            }

            // The integration supplies mono non-interleaved floats. Preserve the recording
            // rate so Wwise can resample it to the output device without changing pitch.
            internal void Format(uint id, AkAudioFormat format) => format.uSampleRate = sampleRate;

            internal bool Read(uint id, uint channel, float[] output)
            {
                int count = channel == 0 ? Math.Min(output.Length, pcm.Length - offset) : 0;
                if (count > 0) Array.Copy(pcm, offset, output, 0, count);
                if (count < output.Length) Array.Clear(output, count, output.Length - count);
                offset += count;
                return offset < pcm.Length;
            }
        }
    }
}
