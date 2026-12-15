using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace GuardianesDelUmbral
{
    // The pattern lives on a plane in front of the player. Use the same 1600 x 900
    // reference scale as GuardianLevel.Draw so the real guide stays on the illuminated thread.
    internal sealed class DawnRitual
    {
        internal static readonly string[] Names = { "Casiopea", "el Carro de la Osa Mayor", "la silueta de Lumbre" };
        const int Dipper = 1, Cat = 2;
        static readonly Vector2[][] Paths =
        {
            new[] { new Vector2(-320, -128), new Vector2(-166, 112), new Vector2(-12, -66),
                new Vector2(140, 148), new Vector2(306, -156) },
            new[] { new Vector2(-355, -50), new Vector2(-235, -143), new Vector2(-98, -128),
                new Vector2(34, -49), new Vector2(354, -14), new Vector2(274, 157), new Vector2(62, 129) },
            new[] { new Vector2(-68, -102), new Vector2(-196, -204), new Vector2(-220, 70),
                new Vector2(0, 189), new Vector2(220, 70), new Vector2(196, -204), new Vector2(68, -102) }
        };

        readonly GuardianPlayer player;
        readonly Transform wisp;
        readonly Camera camera;
        readonly ParticleSystem sparks;
        readonly float secondsPerStar, speed;
        readonly int requiredTurns;
        readonly Texture2D halo;
        const string FillStarEvent = "Play_Rellenar_Estrella";
        const string PauseStarEvent = "Pause_Rellenar_Estrella";
        const string ResumeStarEvent = "Resume_Rellenar_Estrella";
        uint starPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        bool starPaused;
        const string PlayOrbitEvent = "Play_Random_Container_Lumbre";
        const string StopOrbitEvent = "Stop_Random_Container_Lumbre";
        const string OrbitSpeedParameter = "Velocidad_Ruleta";
        const float OrbitSilenceDelay = .16f;
        const float SpeedSmoothingSeconds = .08f;
        readonly float degreesPerSecondAtMaxPitch;
        float orbitSpeed, sentOrbitSpeed;
        uint orbitPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        float lastOrbitMotion;
        const float Reach = 54;
        const float Depth = 5.8f;
        const int LastLight = 3;
        int stage = -1, next;
        float clock, charge, opacity, flash;
        float completionTime;
        Vector2 guide;
        const float OrbitRadius = 182;
        const float MinRadius = 62;
        const float DirectionThreshold = 20;
        const float TurnThreshold = 359.99f; // Allow for rounding in both directions.
        float pointerAngle, angle, sweep, direction, backtrack;
        bool tracking;
        int turns;
        readonly Color[] colors = new Color[3];
        Color tint;
        string title;
        static float Scale => Mathf.Max(.1f, Mathf.Min(Screen.width / 1600f, Screen.height / 900f));

        internal DawnRitual(GuardianLevel level, ParticleSystem sparks, float seconds, float speed, int turns, float turnsPerSecondAtMaxPitch)
        {
            player = level.player;
            camera = player.viewCamera;
            wisp = level.wisp;
            this.sparks = sparks;
            secondsPerStar = seconds;
            this.speed = speed;
            requiredTurns = Mathf.Max(1, turns);
            degreesPerSecondAtMaxPitch = 360f * Mathf.Max(1f, turnsPerSecondAtMaxPitch);
            halo = MakeHalo();
        }

        internal void Dispose()
        {
            StopStarAudio();
            StopOrbitAudio();
            if (halo) Object.Destroy(halo);
        }

        Vector3 InWorld(Vector2 offset) => camera.ScreenToWorldPoint(new Vector3(
            Screen.width * .5f + offset.x * Scale, Screen.height * .5f - offset.y * Scale, Depth));

        static Vector2 ReadMovement()
        {
            var input = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard == null) return input;
            if (keyboard.wKey.isPressed) input.y--;
            if (keyboard.sKey.isPressed) input.y++;
            if (keyboard.aKey.isPressed) input.x--;
            if (keyboard.dKey.isPressed) input.x++;
#else
            if (Input.GetKey(KeyCode.W)) input.y--;
            if (Input.GetKey(KeyCode.S)) input.y++;
            if (Input.GetKey(KeyCode.A)) input.x--;
            if (Input.GetKey(KeyCode.D)) input.x++;
#endif
            return input.normalized;
        }

        void Move(float dt)
        {
            guide += ReadMovement() * (speed * dt);
            guide.x = Mathf.Clamp(guide.x, -610, 610);
            guide.y = Mathf.Clamp(guide.y, -273, 273);
            wisp.position = InWorld(guide);
        }

        void StopStarAudio()
        {
            if (starPlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID && AkSoundEngine.IsInitialized())
                AkSoundEngine.StopPlayingID(starPlayingId, 35);
            starPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
            starPaused = false;
        }

        void OnStarFinished(object cookie, AkCallbackType type, AkCallbackInfo info)
        {
            if (info is AkEventCallbackInfo ended && ended.playingID == starPlayingId)
                starPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void UpdateStarAudio(bool filling)
        {
            if (charge == 0f)
            {
                if (!filling) return;
                // Let the chime ring until the next star. Pause/Resume target the whole emitter.
                StopStarAudio();
                if (wisp && AkSoundEngine.IsInitialized())
                    starPlayingId = AkSoundEngine.PostEvent(FillStarEvent, wisp.gameObject,
                        (uint)AkCallbackType.AK_EndOfEvent, OnStarFinished, null);
                return;
            }

            bool pause = !filling;
            if (pause == starPaused || starPlayingId == AkSoundEngine.AK_INVALID_PLAYING_ID) return;
            if (wisp && AkSoundEngine.IsInitialized())
                AkSoundEngine.PostEvent(pause ? PauseStarEvent : ResumeStarEvent, wisp.gameObject);
            starPaused = pause;
        }

        internal IEnumerator Trace(int index, GuardianFinale.Speaker speaker, float brightness)
        {
            stage = index;
            var points = Paths[index];
            tint = colors[index] = speaker.lantern.color;
            title = speaker.title + "   ·   " + Names[index].ToUpperInvariant();
            next = 0;
            charge = flash = opacity = 0;
            completionTime = 0;
            var from = wisp.position;
            guide = new Vector2(0, 102);
            for (float t = 0; t < .8f; t += Time.deltaTime)
            {
                opacity = Mathf.SmoothStep(0, 1, t / .8f);
                wisp.position = Vector3.Lerp(from, InWorld(guide), opacity);
                yield return null;
            }
            opacity = 1;
            while (next < points.Length)
            {
                float dt = Time.deltaTime;
                if (dt <= 0 || player.SoundMenuOpen || !Application.isFocused)
                {
                    UpdateStarAudio(false);
                    yield return null;
                    continue;
                }
                clock += dt;
                Move(dt);
                flash = Mathf.MoveTowards(flash, 0, dt * 1.8f);
                // Leaving a star pauses its light. A missed movement never erases the drawing.
                bool filling = (guide - points[next]).sqrMagnitude <= Reach * Reach;
                UpdateStarAudio(filling);
                if (filling)
                {
                    charge = Mathf.Min(1, charge + dt / secondsPerStar);
                    if (charge >= 1)
                    {
                        Burst(InWorld(points[next]));
                        next++;
                        charge = 0;
                        flash = 1;
                    }
                }
                speaker.lantern.intensity = brightness * (1 + .38f * charge + 1.1f * flash);
                yield return null;
            }

            from = wisp.position;
            const float completionDuration = 1.6f;
            float fadeStart = index == Cat ? .95f : .65f;
            for (float t = 0; t < completionDuration; t += Time.deltaTime)
            {
                completionTime = t;
                float done = Mathf.SmoothStep(0, 1, t / completionDuration);
                flash = 1 - done;
                opacity = Mathf.SmoothStep(1, 0, (t - fadeStart) / (completionDuration - fadeStart));
                speaker.lantern.intensity = brightness * (1 + flash * 1.1f);
                wisp.position = Vector3.Lerp(from, InWorld(Vector2.zero), done)
                    + camera.transform.up * (.7f * Mathf.Sin(done * Mathf.PI));
                yield return null;
            }
            speaker.lantern.intensity = brightness;
            stage = -1;
        }

        static Vector2 ReadOrbit()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current == null) return Vector2.zero;
            Vector2 pixel = Mouse.current.position.ReadValue();
#else
            Vector2 pixel = Input.mousePosition;
#endif
            if (pixel.x < 0 || pixel.y < 0 || pixel.x >= Screen.width || pixel.y >= Screen.height)
                return Vector2.zero;
            return new Vector2(pixel.x - Screen.width * .5f, Screen.height * .5f - pixel.y) / Scale;
        }

        float Spin(Vector2 offset)
        {
            // Re-anchor after crossing the center, leaving the window or pausing.
            if (offset.sqrMagnitude < MinRadius * MinRadius)
            {
                tracking = false;
                return 0;
            }
            float current = Mathf.Atan2(offset.x, -offset.y) * Mathf.Rad2Deg;
            float frameDelta = Mathf.DeltaAngle(pointerAngle, current);
            float delta = frameDelta;
            pointerAngle = current;
            if (!tracking || Mathf.Abs(delta) > 110)
            {
                tracking = true;
                if (direction == 0) angle = current;
                return 0;
            }

            // Ignore initial hand jitter, then keep the chosen direction for the whole ritual.
            if (direction == 0)
            {
                delta = Mathf.DeltaAngle(angle, current);
                if (Mathf.Abs(delta) < DirectionThreshold) return 0;
                direction = Mathf.Sign(delta);
                title = direction > 0 ? "Seguí en sentido horario" : "Seguí en sentido antihorario";
            }

            // Freeze the marker on reversal. Retracing the same arc earns no extra progress.
            float advance = delta * direction - backtrack;
            if (advance < 0)
            {
                backtrack = Mathf.Repeat(-advance, 360f);
                if (backtrack >= TurnThreshold) backtrack = 0;
                return 0;
            }
            backtrack = 0;
            angle = Mathf.Repeat(angle + direction * advance, 360f);
            sweep += advance;
            if (sweep >= TurnThreshold)
            {
                sweep = Mathf.Max(0, sweep - 360);
                turns++;
                flash = 1;
                if (turns < requiredTurns) Burst(InWorld(offset.normalized * OrbitRadius));
            }
            charge = Mathf.Clamp01((turns + sweep / 360) / requiredTurns);
            // Acquiring a direction can credit several frames at once. Only measure this frame's motion.
            return Mathf.Min(advance, Mathf.Abs(frameDelta));
        }

        void UpdateOrbitAudio(float degreesAdvanced)
        {
            bool advancing = degreesAdvanced > 0;
            if (advancing) lastOrbitMotion = Time.unscaledTime;
            else if (!tracking || Time.unscaledTime - lastOrbitMotion >= OrbitSilenceDelay)
            {
                StopOrbitAudio();
                return;
            }
            if (!wisp || !AkSoundEngine.IsInitialized()) return;

            // Smooth angular velocity in real time before mapping it to the 0–100 pitch curve.
            float dt = Mathf.Max(.001f, Time.unscaledDeltaTime);
            float speed = degreesAdvanced / dt;
            orbitSpeed = orbitSpeed == 0 ? speed
                : Mathf.Lerp(orbitSpeed, speed, 1f - Mathf.Exp(-dt / SpeedSmoothingSeconds));
            float value = Mathf.Round(100f * Mathf.Clamp01(orbitSpeed / degreesPerSecondAtMaxPitch));
            if (value != sentOrbitSpeed)
            {
                AkSoundEngine.SetRTPCValue(OrbitSpeedParameter, value, wisp.gameObject);
                sentOrbitSpeed = value;
            }

            if (advancing && orbitPlayingId == AkSoundEngine.AK_INVALID_PLAYING_ID)
                orbitPlayingId = AkSoundEngine.PostEvent(PlayOrbitEvent, wisp.gameObject,
                    (uint)AkCallbackType.AK_EndOfEvent, OnOrbitFinished, null);
        }

        void OnOrbitFinished(object cookie, AkCallbackType type, AkCallbackInfo info)
        {
            if (info is AkEventCallbackInfo ended && ended.playingID == orbitPlayingId)
                orbitPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void StopOrbitAudio()
        {
            orbitSpeed = 0;
            bool playing = orbitPlayingId != AkSoundEngine.AK_INVALID_PLAYING_ID;
            if (!playing && sentOrbitSpeed == 0) return;
            if (wisp && AkSoundEngine.IsInitialized())
            {
                if (playing) AkSoundEngine.PostEvent(StopOrbitEvent, wisp.gameObject);
                AkSoundEngine.SetRTPCValue(OrbitSpeedParameter, 0f, wisp.gameObject);
            }
            sentOrbitSpeed = 0;
            orbitPlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        internal IEnumerator Release()
        {
            stage = LastLight;
            opacity = 1;
            turns = 0;
            charge = sweep = flash = 0;
            pointerAngle = angle = direction = backtrack = 0;
            tracking = false;
            title = "Elegí un sentido y girá sin hacer clic";
            tint = GuardianUiTheme.Gold;
            while (turns < requiredTurns)
            {
                if (player.SoundMenuOpen || Time.deltaTime <= 0 || !Application.isFocused)
                {
                    tracking = false;
                    StopOrbitAudio();
                    yield return null;
                    continue;
                }
                clock += Time.deltaTime;
                flash = Mathf.MoveTowards(flash, 0, Time.deltaTime * 2.5f);
                wisp.position = InWorld(Vector2.zero) + camera.transform.up * (.04f * Mathf.Sin(clock * 3));
                float degreesAdvanced = Spin(ReadOrbit());
                if (turns >= requiredTurns) break;
                UpdateOrbitAudio(degreesAdvanced);
                yield return null;
            }
            StopOrbitAudio();
            Burst(wisp.position);
            stage = -1;
        }

        void Burst(Vector3 center)
        {
            for (int j = 0; j < 24; j++)
            {
                float angle = j * Mathf.PI / 12;
                var ray = camera.transform.right * Mathf.Cos(angle) + camera.transform.up * Mathf.Sin(angle);
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = center, velocity = ray * (.45f + .23f * (j % 4)),
                    startLifetime = .55f + .07f * (j % 5), startSize = .07f + .015f * (j % 3),
                    startColor = Color.Lerp(tint, Color.white, .45f)
                }, 1);
            }
        }

        // One soft radial mask for the penumbra, halos and small flecks of light.
        static Texture2D MakeHalo()
        {
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "Resplandor del alba", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + .5f) * 2 / size - 1, dy = (y + .5f) * 2 / size - 1;
                float a = Mathf.Max(0, 1 - dx * dx - dy * dy);
                pixels[y * size + x] = new Color(1, 1, 1, a * a * a);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        void Glow(Vector2 p, float radius, Color color)
        {
            var before = GUI.color;
            GUI.color = before * color;
            GUI.DrawTexture(new Rect(p.x - radius, p.y - radius, radius * 2, radius * 2), halo);
            GUI.color = before;
        }

        static void Stroke(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 v = b - a;
            float length = v.magnitude;
            if (length < .1f) return;
            var matrix = GUI.matrix;
            // Work in the HUD's local space, including when Game view is scaled.
            GUI.matrix = matrix * Matrix4x4.TRS(a,
                Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg), Vector3.one);
            GuardianUiTheme.Fill(new Rect(-.5f, -width * .5f, length + 1, width), color);
            GUI.matrix = matrix;
        }

        static Vector2 Radial(float angle) => new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));

        static void Ring(Vector2 center, float radius, float amount, float width, Color color, float sign = 1)
        {
            int steps = Mathf.CeilToInt(amount * 56);
            Vector2 last = center + Vector2.down * radius;
            for (int i = 1; i <= steps; i++)
            {
                Vector2 point = center + Radial(sign * Mathf.Min(i / 56f, amount) * 2 * Mathf.PI) * radius;
                Stroke(last, point, width, color);
                last = point;
            }
        }

        void Star(Vector2 p, float r, Color color)
        {
            Glow(p, 2.8f * r, new Color(color.r, color.g, color.b, .48f));
            var old = GUI.color;
            GUI.color = old * color;
            GUI.DrawTexture(new Rect(p.x - r, p.y - r * .16f, r * 2, r * .32f), halo);
            GUI.DrawTexture(new Rect(p.x - r * .16f, p.y - r * 1.3f, r * .32f, r * 2.6f), halo);
            GUI.color = old;
            Glow(p, r * .38f, Color.white);
        }

        static void TraceThread(Vector2 from, Vector2 to, float progress, Color color)
            => Stroke(from, Vector2.Lerp(from, to, progress), 2, color);

        void RevealStar(Vector2 position, float radius, float progress, Color color)
        {
            if (progress <= 0) return;
            float size = progress + .28f * Mathf.Sin(progress * Mathf.PI);
            Star(position, radius * size, color);
        }

        // Draw the finer threads in the pause after the last star is charged.
        void DrawCatFace(Vector2 center, Color silk)
        {
            float Reveal(float start, float duration) => Mathf.SmoothStep(0, 1, (completionTime - start) / duration);
            float ears = Reveal(0, .30f) * 2;
            float eyes = Reveal(.08f, .34f) * 4;
            float muzzle = Reveal(.24f, .24f) * 2;
            float whiskers = Reveal(.35f, .26f);
            float eyeGlow = Reveal(.32f, .22f);
            float noseGlow = Reveal(.38f, .19f);
            float whiskerGlow = Reveal(.54f, .20f);
            var gold = GuardianUiTheme.Gold;
            Vector2 nose = center + new Vector2(0, 64);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 At(float x, float y) => center + new Vector2(side * x, y);
                TraceThread(At(115, -99), At(171, -145), ears, silk);
                TraceThread(At(171, -145), At(177, -64), ears - 1, silk);

                TraceThread(At(52, 20), At(87, -2), eyes, silk);
                TraceThread(At(87, -2), At(128, -5), eyes - 1, silk);
                TraceThread(At(128, -5), At(98, 28), eyes - 2, silk);
                TraceThread(At(98, 28), At(52, 20), eyes - 3, silk);
                RevealStar(At(88, 15), 21, eyeGlow, gold);

                TraceThread(At(148, 52), At(285, 30), whiskers, silk);
                TraceThread(At(142, 77), At(274, 113), whiskers, silk);
                RevealStar(At(285, 30), 8, whiskerGlow, silk);
                RevealStar(At(274, 113), 8, whiskerGlow, silk);

                TraceThread(At(15, 53), nose, muzzle, gold);
                TraceThread(At(0, 86), At(23, 99), muzzle - .5f, silk);
                TraceThread(At(23, 99), At(43, 89), muzzle - 1, silk);
            }
            TraceThread(nose, nose + Vector2.up * 22, muzzle - .25f, silk);
            TraceThread(nose + new Vector2(-15, -11), nose + new Vector2(15, -11), muzzle, gold);
            RevealStar(nose, 13, noseGlow, gold);
        }

        void DrawStars(Vector2 center, float pulse)
        {
            var points = Paths[stage];
            bool complete = next == points.Length;
            var silk = Color.Lerp(tint, Color.white, .52f);
            var dim = new Color(silk.r, silk.g, silk.b, .44f);
            for (int i = 1; i < points.Length; i++)
            {
                var a = center + points[i - 1];
                var b = center + points[i];
                Stroke(a, b, i < next ? 3 : 1.5f, i < next ? silk : dim);
            }
            // Cassiopeia stays open. Close only the bowl of the Dipper and the cat's forehead.
            if (stage == Dipper || stage == Cat)
            {
                int join = stage == Dipper ? 3 : 0;
                Stroke(center + points[points.Length - 1], center + points[join],
                    complete ? 3 : 1.5f, complete ? silk : dim);
            }
            if (complete && stage == Cat) DrawCatFace(center, silk);
            if (!complete)
            {
                Vector2 goal = center + points[next];
                if (next > 0) Stroke(center + points[next - 1], center + guide, 1.8f, tint);
                Glow(goal, 82 + 19 * pulse, new Color(tint.r, tint.g, tint.b, .52f));
                Ring(goal, Reach, 1, 2, dim);
                Ring(goal, Reach, charge, 4, silk);
                for (int j = 0; j < 4; j++)
                    Star(goal + Radial(j * Mathf.PI * .5f + clock * .55f) * Reach, 9, silk);
            }
            for (int i = 0; i < points.Length; i++)
            {
                var pt = center + points[i];
                if (i < next) Star(pt, 17 + (i == next - 1 ? flash * 22 : 0), silk);
                else if (i == next) Star(pt, 25 + pulse * 8, Color.white);
                else Star(pt, 9, dim);
            }
            if (!complete)
            {
                Glow(center + guide, 35, GuardianUiTheme.Gold);
                Star(center + guide, 17, Color.white);
            }
        }

        void DrawRelease(Vector2 center, float pulse)
        {
            var gold = GuardianUiTheme.Gold;
            var silk = GuardianUiTheme.Ivory;
            var orbit = new Color(gold.r, gold.g, gold.b, .5f);
            float sign = direction < 0 ? -1 : 1;
            Ring(center, OrbitRadius, 1, 2, orbit);
            Ring(center, OrbitRadius - 12, 1, 2, orbit);
            Ring(center, OrbitRadius - 12, charge, 6 + flash * 3, silk, sign);

            // One jewel for each full turn. The guardian lights follow the earned angle.
            for (int i = 0; i < requiredTurns; i++)
            {
                var mark = center + Radial(sign * (i + 1) * (Mathf.PI * 2 / requiredTurns)) * (OrbitRadius - 12);
                Star(mark, i < turns ? 19 : 10, i < turns ? silk : gold);
            }

            float radians = angle * Mathf.Deg2Rad;
            for (int i = 0; i < colors.Length; i++)
            {
                Color color = colors[i];
                for (int j = 0; j < 12; j++)
                {
                    float a = radians + i * (Mathf.PI * 2 / colors.Length) - sign * j * .075f;
                    Vector2 p = center + Radial(a) * (Mathf.Lerp(133, 24, charge) + j * 1.5f);
                    if (j == 0) Star(p, 25 + flash * 8, color);
                    else Glow(p, 15 - j, color);
                }
            }

            if (tracking)
            {
                Vector2 bearing = Radial(radians);
                Stroke(center + bearing * (OrbitRadius - 22), center + bearing * (OrbitRadius + 20), 3, silk);
                Star(center + bearing * OrbitRadius, 23, Color.white);
            }
            Glow(center, 55 + 120 * charge + pulse * 10 + flash * 38, gold);
            Star(center, 32 + charge * 44, Color.white);
        }

        internal void Draw(GuardianUiTheme ui, float width, float height)
        {
            if (stage < 0 || opacity <= 0) return;
            Vector2 center = new Vector2(width * .5f, height * .5f);
            float pulse = .5f + .5f * Mathf.Sin(clock * 4);
            bool release = stage == LastLight;
            var saved = GUI.color;
            GUI.color = saved * new Color(1, 1, 1, opacity);
            GuardianUiTheme.Fill(new Rect(0, 0, width, height), new Color(.01f, .026f, .045f, .25f));
            Glow(center, 685, new Color(.008f, .027f, .052f, .68f));
            Glow(new Vector2(center.x, 5), 445, new Color(.01f, .025f, .03f, .84f));
            ui.Label(new Rect(0, 26, width, 36), "Ritual del Último Amanecer", ui.CenterHeading);
            ui.Label(new Rect(0, 69, width, 29), release ? "EL VUELO DE LUMBRE" : title, ui.CenterEyebrow);
            ui.Divider(new Rect(center.x - 160, 97, 320, 32));

            if (release) DrawRelease(center, pulse);
            else DrawStars(center, pulse);

            if (release || next < Paths[stage].Length)
                DrawControls(ui, new Rect(center.x - 350, height - 151, 700, 143), release);
            GUI.color = saved;
        }

        void DrawControls(GuardianUiTheme ui, Rect plate, bool release)
        {
            ui.Panel(plate);
            if (release)
            {
                ui.Label(new Rect(plate.x, plate.y + 33, 700, 33), "Girá el mouse alrededor de Lumbre para liberarla.", ui.CenterBody);
                ui.Label(new Rect(plate.x, plate.y + 73, 700, 30), title, ui.CenterSmall);
            }
            else
            {
                ui.Label(new Rect(plate.x, plate.y + 33, 700, 32), "Quedate sobre la estrella que late.", ui.CenterBody);
                ui.Label(new Rect(plate.x + 50, plate.y + 72, 600, 30),
                    "W   A   S   D", ui.CenterSmall);
            }
        }
    }
}
