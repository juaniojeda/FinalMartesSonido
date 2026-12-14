using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuardianesDelUmbral
{
    // A take is private to one trip through the forest. Never store the voice in PlayerPrefs.
    internal static class LumbreRecording
    {
        static AudioClip clip;
        static float[] pcm;
        static bool warned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Forget()
        {
            if (clip) UnityEngine.Object.Destroy(clip);
            clip = null;
            pcm = null;
            warned = false;
        }

        internal static void Keep(float[] take)
        {
            Forget();
            if (take == null || take.Length == 0) return;
            pcm = take;
#if UNITY_EDITOR
            // The Windows player has Disable Unity Audio enabled. Keep the identical
            // mono PCM there, since it can be fed directly to the Wwise source.
            clip = AudioClip.Create("Maullido de Lumbre", take.Length, 1, LumbreRecorder.Rate, false);
            if (clip && clip.SetData(take, 0))
            {
                clip.hideFlags = HideFlags.DontSave;
                pcm = null;
            }
            else if (clip)
            {
                UnityEngine.Object.Destroy(clip);
                clip = null;
            }
#endif
        }

        internal static LumbreVoice Speak(GameObject emitter, int repetitions)
        {
            if (clip && pcm == null)
            {
                var data = new float[clip.samples];
                if (clip.GetData(data, 0)) pcm = data;
            }
            if (pcm == null) return null;
            var voice = LumbreVoice.Play(emitter, pcm, LumbreRecorder.Rate, repetitions);
            if (voice == null && !warned)
            {
                warned = true;
                Debug.LogWarning($"Lumbre sigue sin voz. Revisá {LumbreVoice.EventName}, su fuente Wwise Audio Input y el banco SB_SFX.");
            }
            return voice;
        }
    }

    internal sealed class LumbreVoiceMenu : IDisposable
    {
        const string MicKey = "Lumbre.Microphone";
        readonly LumbreRecorder recorder = new();
        readonly DropdownField devices;
        readonly Button record, listen, use, refresh, skip;
        readonly Label hint;
        readonly VisualElement wave;
        readonly float[] peaks = new float[72];
        float[] take;
        float started;
        int lastBar;
        bool available, open;
        internal bool AudioActive => recorder.Recording || recorder.Playing;

        internal LumbreVoiceMenu(VisualElement view, Action<float[]> play)
        {
            devices = view.Q<DropdownField>("voice-device");
            record = view.Q<Button>("voice-record");
            listen = view.Q<Button>("voice-listen");
            use = view.Q<Button>("voice-use");
            skip = view.Q<Button>("voice-skip");
            refresh = view.Q<Button>("voice-refresh");
            hint = view.Q<Label>("voice-hint");
            wave = view.Q("voice-wave");
            wave.generateVisualContent += DrawWave;
            devices.RegisterValueChangedCallback(e =>
            {
                if (devices.index >= 0) PlayerPrefs.SetString(MicKey, e.newValue);
            });
            refresh.clicked += RefreshDevices;
            record.clicked += ToggleRecording;
            listen.clicked += TogglePreview;
            use.clicked += () => { if (open && take != null && !recorder.Recording) play(take); };
            skip.clicked += () => { if (open && !recorder.Recording) play(null); };
        }

        internal void Open()
        {
            open = true;
            RefreshDevices();
        }

        void RefreshDevices()
        {
            if (!open || recorder.Recording) return;
            try
            {
                var names = LumbreRecorder.Devices();
                available = names.Length > 1;
                var choices = new List<string>();
                foreach (string name in names)
                {
                    string display = name;
                    for (int i = 2; choices.Contains(display); i++) display = name + " (" + i + ")";
                    choices.Add(display);
                }
                string saved = PlayerPrefs.GetString(MicKey, names[0]);
                int selected = choices.IndexOf(saved);
                devices.choices = choices;
                devices.SetValueWithoutNotify(choices[Math.Max(selected, 0)]);
                UpdateControls(!available ? "No hay micrófono. Conectá uno o jugá sin grabar."
                    : selected < 0 ? "El micrófono anterior no está. Revisá la selección."
                    : take != null ? "Podés escuchar tu toma o grabarla de nuevo." : "Pulsá Grabar cuando estés listo.");
            }
            catch (Exception)
            {
                available = false;
                UpdateControls("No se pudo obtener la lista de micrófonos.");
            }
        }

        void ToggleRecording()
        {
            if (!open) return;
            try
            {
                if (recorder.Recording) { Finish(); return; }
                var current = LumbreRecorder.Devices();
                int index = devices.index;
                if (index < 0 || index >= current.Length || current.Length != devices.choices.Count ||
                    (index > 0 && !devices.value.StartsWith(current[index], StringComparison.Ordinal)))
                {
                    RefreshDevices();
                    UpdateControls("La lista cambió. Confirmá el micrófono y volvé a grabar.");
                    return;
                }
                recorder.Record(index);
                take = null;
                started = Time.realtimeSinceStartup;
                lastBar = 0;
                Array.Clear(peaks, 0, peaks.Length);
                UpdateControls("Grabando… Pulsá Detener cuando termines.");
            }
            catch (Exception ex) { Failed(ex); }
        }

        internal void Tick()
        {
            if (!open || (!recorder.Playing && !recorder.Recording)) return;
            try
            {
                recorder.Tick();
                if (recorder.Recording)
                {
                    int bar = Mathf.Min(peaks.Length - 1, (int)(recorder.Seconds * peaks.Length / LumbreRecorder.MaxSeconds));
                    for (; lastBar <= bar; lastBar++) peaks[lastBar] = recorder.Level;
                    peaks[bar] = Mathf.Max(peaks[bar], recorder.Level);
                    if (recorder.Seconds >= LumbreRecorder.MaxSeconds ||
                        Time.realtimeSinceStartup - started >= LumbreRecorder.MaxSeconds) Finish();
                }
                else if (!recorder.Playing) UpdateControls("Podés usar esta toma o grabar otra.");
                wave.MarkDirtyRepaint();
            }
            catch (Exception ex) { Failed(ex); }
        }

        void Finish()
        {
            take = Trim(recorder.Finish());
            Array.Clear(peaks, 0, peaks.Length);
            if (take == null)
            {
                UpdateControls("No se escuchó el maullido. Acercate al micrófono y probá otra vez.");
                return;
            }
            for (int i = 0; i < take.Length; i++)
            {
                int bar = i * peaks.Length / take.Length;
                peaks[bar] = Mathf.Max(peaks[bar], Mathf.Abs(take[i]));
            }
            UpdateControls("Escuchá tu maullido antes de entrar al bosque.");
        }

        // Leave a little air around the voice. Fade both cuts to avoid a click at playback.
        internal static float[] Trim(float[] data)
        {
            const int rate = LumbreRecorder.Rate;
            int first = 0, last = data.Length - 1;
            while (first <= last && Mathf.Abs(data[first]) < .005f) first++;
            while (last >= first && Mathf.Abs(data[last]) < .005f) last--;
            if (last - first < rate / 14) return null;
            first = Mathf.Max(0, first - rate / 24);
            last = Mathf.Min(data.Length - 1, last + rate / 10);
            var result = new float[last - first + 1];
            Array.Copy(data, first, result, 0, result.Length);
            const int fade = rate / 150;
            for (int i = 0; i < fade; i++)
            {
                result[i] *= (float)i / fade;
                result[result.Length - 1 - i] *= (float)i / fade;
            }
            return result;
        }

        void TogglePreview()
        {
            if (!open || recorder.Recording || take == null) return;
            try
            {
                if (recorder.Playing) recorder.Stop();
                else
                {
                    recorder.Preview(take);
                    started = Time.realtimeSinceStartup;
                }
                UpdateControls(recorder.Playing ? "Escuchando tu maullido…" : "Podés usar esta toma o grabar otra.");
            }
            catch (Exception ex) { Failed(ex); }
        }

        void Failed(Exception ex)
        {
            recorder.Stop();
            UpdateControls(ex is InvalidOperationException ? ex.Message : "No se pudo abrir el dispositivo de audio.");
        }

        void UpdateControls(string message)
        {
            bool active = recorder.Recording;
            devices.SetEnabled(available && !active && !recorder.Playing);
            refresh.SetEnabled(!active && !recorder.Playing);
            record.SetEnabled(available && !recorder.Playing);
            record.text = active ? "Detener" : take != null ? "Volver a grabar" : "Grabar";
            record.EnableInClassList("recording", active);
            listen.SetEnabled(!active && take != null);
            listen.text = recorder.Playing ? "Detener" : "Escuchar";
            use.SetEnabled(!active && take != null);
            skip.SetEnabled(!active);
            hint.text = message;
            wave.MarkDirtyRepaint();
        }

        void DrawWave(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            var rect = wave.contentRect;
            float mid = rect.center.y;
            float progress = recorder.Recording ? recorder.Seconds / LumbreRecorder.MaxSeconds
                : recorder.Playing && take != null ? (Time.realtimeSinceStartup - started) * LumbreRecorder.Rate / take.Length : 0;
            p.lineWidth = 2;
            p.lineCap = LineCap.Round;
            for (int i = 0; i < peaks.Length; i++)
            {
                float x = (i + .5f) / peaks.Length;
                p.strokeColor = x <= progress ? new Color(.55f, 1, .9f) : new Color(.96f, .78f, .45f, take == null ? .46f : .94f);
                x = Mathf.Lerp(rect.xMin + 9, rect.xMax - 9, x);
                float h = .6f + Mathf.Sqrt(peaks[i]) * rect.height * .42f;
                p.BeginPath();
                p.MoveTo(new Vector2(x, mid - h));
                p.LineTo(new Vector2(x, mid + h));
                p.Stroke();
            }
        }

        internal void Interrupt()
        {
            if (!recorder.Recording && !recorder.Playing) return;
            recorder.Stop();
            if (take == null) Array.Clear(peaks, 0, peaks.Length);
            UpdateControls("Audio detenido. Podés volver a intentarlo.");
        }

        internal void Close()
        {
            open = false;
            recorder.Stop();
            take = null;
            Array.Clear(peaks, 0, peaks.Length);
        }

        public void Dispose()
        {
            wave.generateVisualContent -= DrawWave;
            recorder.Dispose();
        }
    }
}
