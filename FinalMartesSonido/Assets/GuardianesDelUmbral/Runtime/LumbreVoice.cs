using System;
using UnityEngine;

namespace GuardianesDelUmbral
{
    // The voice event targets one Audio Input source. Pitch is authored in Wwise.
    internal sealed class LumbreVoice
    {
        internal const string EventName = "Play_Maullido_Lumbre";
        const uint AudioInputPluginId = 200; // AkPluginActivatorConstants.AkAudioInput = 0x00C80002.
        const float GapSeconds = .09f;
        readonly GameObject emitter;
        readonly float[] pcm;
        readonly uint sampleRate;
        readonly int repetitions;
        readonly float timeout;
        uint playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        Take take;
        int completed;
        float elapsed, gap;
        internal float Mouth { get; private set; }

        LumbreVoice(GameObject emitter, float[] samples, int sampleRate, int repetitions)
        {
            this.emitter = emitter;
            pcm = samples;
            this.sampleRate = (uint)sampleRate;
            this.repetitions = Math.Max(1, repetitions);
            // Allow for the lowest authored pitch (-300 cents) plus a stalled audio device.
            timeout = samples.Length / (float)sampleRate * 1.2f + 1f;
        }

        internal static LumbreVoice Play(GameObject emitter, float[] samples, int sampleRate, int repetitions)
        {
            if (!emitter || !emitter.activeInHierarchy || samples == null || samples.Length == 0 ||
                sampleRate <= 0 || !AkSoundEngine.IsInitialized()) return null;

            // Older banks do not contain the optional voice. Retry on the next line if needed.
            uint count = 4;
            using var objects = new AkObjectInfoArray((int)count);
            var result = AkSoundEngine.QueryAudioObjectIDs(EventName, ref count, objects);
            if (count == 0 || (result != AKRESULT.AK_Success && result != AKRESULT.AK_PartialSuccess))
                return null;
            if (!AkSoundEngine.IsPluginRegistered(AkPluginType.AkPluginTypeSource,
                    AkSoundEngine.AKCOMPANYID_AUDIOKINETIC, AudioInputPluginId)) return null;

            // A direct council rehearsal can skip the forest's guide emitter setup.
            if (!emitter.TryGetComponent<AkGameObj>(out var source)) source = emitter.AddComponent<AkGameObj>();
            if (!source || !source.GameObjIsRegistered()) return null;
            AkSoundEngine.SetObjectPosition(emitter, emitter.transform);

            var line = new LumbreVoice(emitter, samples, sampleRate, repetitions);
            return line.Post() ? line : null;
        }

        bool Post()
        {
            // One event per meow lets Wwise draw a fresh pitch. Each callback has its own read cursor.
            elapsed = gap = 0;
            take = new Take(pcm, sampleRate);
            playingId = AkAudioInputManager.PostAudioInputEvent(EventName, emitter, take.Read, take.Format);
            return playingId != AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        internal float Tick(float dt)
        {
            if (playingId == AkSoundEngine.AK_INVALID_PLAYING_ID) return 1;
            elapsed += dt;
            if (!emitter || !AkSoundEngine.IsInitialized() || elapsed >= timeout)
            {
                Stop();
                return 1;
            }

            float fraction = take.Progress;
            float open = Mathf.Sin(Mathf.PI * fraction);
            Mouth = Mathf.MoveTowards(Mouth, open, dt * 12f);
            if (fraction < 1) return (completed + fraction) / repetitions;

            // The last PCM buffer can be queued before it has actually finished playing.
            if (dt > 0 && AkSoundEngine.GetEventIDFromPlayingID(playingId) == AkSoundEngine.AK_INVALID_UNIQUE_ID)
            {
                gap += dt;
                if (completed + 1 == repetitions)
                {
                    playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
                    Mouth = 0;
                    return 1;
                }
                if (gap >= GapSeconds)
                {
                    completed++;
                    if (!Post()) return 1;
                    return (float)completed / repetitions;
                }
            }
            return Mathf.Min(.995f, (completed + 1f) / repetitions);
        }

        internal void Stop()
        {
            uint previous = playingId;
            playingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
            Mouth = 0;
            if (previous != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(previous, 35);
        }

        // The audio thread only reads the shared, immutable recording and publishes its position.
        sealed class Take
        {
            readonly float[] pcm;
            readonly uint sampleRate;
            volatile int offset;
            internal float Progress => offset / (float)pcm.Length;

            internal Take(float[] samples, uint rate)
            {
                pcm = samples;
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
