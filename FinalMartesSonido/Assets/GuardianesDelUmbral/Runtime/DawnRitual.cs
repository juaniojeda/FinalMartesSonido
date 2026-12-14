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
        internal static readonly string[] Names = { "la semilla", "el eco", "el lucero" };
        static readonly Vector2[][] Paths =
        {
            new[] { new Vector2(-245, 142), new Vector2(-168, -58), new Vector2(38, -150),
                new Vector2(245, -173), new Vector2(135, 46), new Vector2(-56, 134) },
            new[] { new Vector2(-264, 80), new Vector2(-186, -114), new Vector2(0, -196),
                new Vector2(215, -95), new Vector2(214, 103), new Vector2(27, 184),
                new Vector2(-105, 80), new Vector2(0, -40) },
            new[] { new Vector2(0, -218), new Vector2(136, 182), new Vector2(-232, -64),
                new Vector2(232, -64), new Vector2(-136, 182) }
        };

        readonly GuardianPlayer player;
        readonly Transform wisp;
        readonly Camera camera;
        readonly ParticleSystem sparks;
        readonly float secondsPerStar, speed, holdDuration;
        readonly Texture2D halo;
        const float Reach = 54;
        const float Depth = 5.8f;
        const int LastLight = 3;
        int stage = -1, next;
        float clock, charge, opacity, flash;
        Vector2 guide, target, lastMouse;
        readonly Color[] colors = new Color[3];
        Color tint;
        string title, count;
        static float Scale => Mathf.Max(.1f, Mathf.Min(Screen.width / 1600f, Screen.height / 900f));

        internal DawnRitual(GuardianLevel level, ParticleSystem sparks, float seconds, float speed, float hold)
        {
            player = level.player;
            camera = player.viewCamera;
            wisp = level.wisp;
            this.sparks = sparks;
            secondsPerStar = seconds;
            this.speed = speed;
            holdDuration = hold;
            halo = MakeHalo();
        }

        internal void Dispose()
        {
            if (halo) Object.Destroy(halo);
        }

        Vector3 InWorld(Vector2 offset) => camera.ScreenToWorldPoint(new Vector3(
            Screen.width * .5f + offset.x * Scale, Screen.height * .5f - offset.y * Scale, Depth));

        static Vector2 Pointer(Vector2 pixel) => new Vector2(pixel.x - Screen.width * .5f,
            Screen.height * .5f - pixel.y) / Scale;

        static void ReadInput(out Vector2 direction, out Vector2 pointer, out bool held)
        {
            direction = pointer = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null) pointer = Pointer(mouse.position.ReadValue());
            if (k != null)
            {
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) direction.x--;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) direction.x++;
                if (k.wKey.isPressed || k.upArrowKey.isPressed) direction.y--;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) direction.y++;
            }
            held = (k != null && (k.eKey.isPressed || k.spaceKey.isPressed))
                || (mouse != null && mouse.leftButton.isPressed);
#else
            direction = new Vector2(Input.GetAxisRaw("Horizontal"), -Input.GetAxisRaw("Vertical"));
            pointer = Pointer(Input.mousePosition);
            held = Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space) || Input.GetMouseButton(0);
#endif
        }

        static bool PointerPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        void Move(float dt)
        {
            ReadInput(out var direction, out var pointer, out _);
            if (direction.sqrMagnitude > 0)
                target = guide + direction.normalized * (speed * dt);
            else if ((pointer - lastMouse).sqrMagnitude > .01f || PointerPressed())
                target = pointer;
            lastMouse = pointer;
            target.x = Mathf.Clamp(target.x, -610, 610);
            target.y = Mathf.Clamp(target.y, -273, 273);
            guide = Vector2.MoveTowards(guide, target, speed * dt);
            wisp.position = InWorld(guide);
        }

        internal IEnumerator Trace(int index, GuardianFinale.Speaker speaker, float brightness)
        {
            stage = index;
            var points = Paths[index];
            tint = colors[index] = speaker.lantern.color;
            title = speaker.title + "   ·   " + Names[index].ToUpperInvariant();
            next = 0;
            count = "0  /  " + points.Length;
            charge = flash = opacity = 0;
            var from = wisp.position;
            guide = target = new Vector2(0, 102);
            ReadInput(out _, out lastMouse, out _);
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
                    ReadInput(out _, out lastMouse, out _);
                    yield return null;
                    continue;
                }
                clock += dt;
                Move(dt);
                flash = Mathf.MoveTowards(flash, 0, dt * 1.8f);
                // Leaving a star pauses its light. A missed movement never erases the drawing.
                if ((guide - points[next]).sqrMagnitude <= Reach * Reach)
                {
                    charge = Mathf.Min(1, charge + dt / secondsPerStar);
                    if (charge >= 1)
                    {
                        Burst(InWorld(points[next]));
                        next++;
                        count = next + "  /  " + points.Length;
                        charge = 0;
                        flash = 1;
                    }
                }
                speaker.lantern.intensity = brightness * (1 + .38f * charge + 1.1f * flash);
                yield return null;
            }

            from = wisp.position;
            for (float t = 0; t < 1.6f; t += Time.deltaTime)
            {
                float done = Mathf.SmoothStep(0, 1, t / 1.6f);
                flash = 1 - done;
                opacity = Mathf.SmoothStep(1, 0, (t - .65f) / .95f);
                speaker.lantern.intensity = brightness * (1 + flash * 1.1f);
                wisp.position = Vector3.Lerp(from, InWorld(Vector2.zero), done)
                    + camera.transform.up * (.7f * Mathf.Sin(done * Mathf.PI));
                yield return null;
            }
            speaker.lantern.intensity = brightness;
            stage = -1;
        }

        internal IEnumerator Release()
        {
            stage = LastLight;
            opacity = 1;
            charge = 0;
            tint = GuardianUiTheme.Gold;
            bool armed = false;
            while (charge < 1)
            {
                ReadInput(out _, out _, out bool held);
                if (player.SoundMenuOpen || Time.deltaTime <= 0 || !Application.isFocused)
                {
                    armed = false;
                    yield return null;
                    continue;
                }
                if (!held) armed = true;
                clock += Time.deltaTime;
                charge = Mathf.MoveTowards(charge, armed && held ? 1 : 0, Time.deltaTime / holdDuration);
                wisp.position = InWorld(Vector2.zero) + camera.transform.up * (.04f * Mathf.Sin(clock * 3));
                if (charge < 1) yield return null;
            }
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

        static void Ring(Vector2 center, float radius, float amount, float width, Color color)
        {
            int steps = Mathf.CeilToInt(amount * 56);
            Vector2 last = center + Vector2.down * radius;
            for (int i = 1; i <= steps; i++)
            {
                Vector2 point = center + Radial(Mathf.Min(i / 56f, amount) * 2 * Mathf.PI) * radius;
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
            if (complete && stage != 1)
            {
                Stroke(center + points[0], center + points[points.Length - 1], 3, silk);
                if (stage == 0) Stroke(center + points[0], center + points[3], 2, silk);
            }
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
            Ring(center, 106, 1, 2, new Color(gold.r, gold.g, gold.b, .4f));
            Ring(center, 106, charge, 5, GuardianUiTheme.Ivory);
            for (int i = 0; i < 3; i++)
            {
                Color c = colors[i];
                for (int j = 0; j < 12; j++)
                {
                    float a = i * (Mathf.PI * 2 / 3) + clock * .7f + charge * 4 - j * .07f;
                    Vector2 p = center + Radial(a) * (Mathf.Lerp(180, 6, charge) + j * 3);
                    if (j == 0) Star(p, 27, c);
                    else Glow(p, 15 - j, c);
                }
            }
            Glow(center, 55 + 135 * charge + pulse * 10, gold);
            Star(center, 32 + charge * 62, Color.white);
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

            var plate = new Rect(center.x - 350, height - 151, 700, 143);
            ui.Panel(plate);
            if (release)
            {
                ui.Label(new Rect(plate.x, plate.y + 33, 700, 33), "Abrí las manos. Que el viento la lleve a casa.", ui.CenterBody);
                ui.Label(new Rect(plate.x, plate.y + 73, 700, 30),
                    "Mantené E, Espacio o clic para liberar a Lumbre", ui.CenterSmall);
            }
            else
            {
                bool complete = next == Paths[stage].Length;
                string hint = complete ? "La constelación despierta" : "Llevá a Lumbre a la estrella que late y quedate en el círculo.";
                ui.Label(new Rect(plate.x, plate.y + 33, 700, 32), hint, ui.CenterBody);
                ui.Label(new Rect(plate.x + 50, plate.y + 72, 600, 30),
                    "Mouse   ·   WASD   ·   Flechas", ui.CenterSmall);
                ui.Label(new Rect(plate.xMax - 155, plate.y + 72, 104, 30), count, ui.CenterEyebrow);
            }
            GUI.color = saved;
        }
    }
}
