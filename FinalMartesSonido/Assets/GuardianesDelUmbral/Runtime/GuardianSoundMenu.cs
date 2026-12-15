using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace GuardianesDelUmbral
{
    internal sealed class GuardianSoundMenu
    {
        static readonly string[] Labels = { "General", "Música", "Efectos" };
        static readonly Rect Resume = new Rect(-190, 126, 380, 93);
        static float Scale => Mathf.Max(.1f, Mathf.Min(Screen.width / 1400f, Screen.height / 810f));
        static Rect Bar(int row) => new Rect(-112, -84 + 70 * row, 302, 46);

        GuardianUiTheme ui;
        readonly GuardianButtonWaves waves = new();
        bool hasUiSoundBank;
        int selected;
        int dragging = -1;
        Vector2 pointer;
        bool resumeHovered, cursorHovered;
        float resumeScale = 1f, startScale = 1f, transitionStart;

        public void Hide()
        {
            dragging = -1;
            pointer = Vector2.zero;
            resumeHovered = false;
            UpdateCursor(false);
            resumeScale = startScale = 1f;
            waves.Stop();
        }

        void UpdateCursor(bool interactive)
        {
            if (cursorHovered == interactive) return;
            cursorHovered = interactive;
            GuardianUiTheme.SetCursor(interactive);
        }

        public void Dispose()
        {
            if (hasUiSoundBank) AkBankManager.UnloadBank(LobbyController.UiSoundBank);
            waves.Dispose();
        }

        public void PlayResumeSound(GameObject emitter) => PlayButtonSound(LobbyController.ClickSound, emitter);

        void PlayButtonSound(string eventName, GameObject emitter)
        {
            if (!emitter || !AkSoundEngine.IsInitialized()) return;
            if (!hasUiSoundBank)
            {
                AkBankManager.LoadBank(LobbyController.UiSoundBank, false, false);
                hasUiSoundBank = true;
            }
            AkSoundEngine.PostEvent(eventName, emitter);
        }

        static float Volume(int row) => row switch
        {
            0 => ForestLobbySettings.MasterVolume,
            1 => ForestLobbySettings.MusicVolume,
            _ => ForestLobbySettings.SfxVolume
        };

        void SetVolume(float value)
        {
            if (Mathf.Approximately(Volume(selected), value)) return;
            switch (selected)
            {
                case 0: ForestLobbySettings.MasterVolume = value; break;
                case 1: ForestLobbySettings.MusicVolume = value; break;
                default: ForestLobbySettings.SfxVolume = value; break;
            }
        }

        // Match the lobby's 5% ease-out-back, centred on the pause menu button.
        void UpdateResumeHover(GameObject emitter)
        {
            Vector2 local = Resume.center + (pointer - Resume.center) / resumeScale;
            bool hover = dragging < 0 && Resume.Contains(local);
            if (hover != resumeHovered)
            {
                startScale = resumeScale;
                transitionStart = Time.unscaledTime;
                resumeHovered = hover;
                if (hover) PlayButtonSound(LobbyController.HoverSound, emitter);
            }
            float t = Mathf.Clamp01((Time.unscaledTime - transitionStart) / (hover ? .32f : .19f)) - 1f;
            float back = hover ? 1.70158f : 0f;
            float eased = 1f + t * t * ((back + 1f) * t + back);
            resumeScale = Mathf.LerpUnclamped(startScale, hover ? 1.05f : 1f, eased);
            if (hover) waves.Tick(true);
            else waves.Stop();
        }

        public bool HandleInput(GameObject emitter)
        {
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            bool down = mouse != null && mouse.leftButton.wasPressedThisFrame;
            bool held = mouse != null && mouse.leftButton.isPressed;
            var cursor = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            bool left = keyboard != null && keyboard.leftArrowKey.wasPressedThisFrame;
            bool right = keyboard != null && keyboard.rightArrowKey.wasPressedThisFrame;
            bool prev = keyboard != null && keyboard.upArrowKey.wasPressedThisFrame;
            bool next = keyboard != null && keyboard.downArrowKey.wasPressedThisFrame;
#else
            bool down = Input.GetMouseButtonDown(0), held = Input.GetMouseButton(0);
            Vector2 cursor = Input.mousePosition;
            bool left = Input.GetKeyDown(KeyCode.LeftArrow), right = Input.GetKeyDown(KeyCode.RightArrow);
            bool prev = Input.GetKeyDown(KeyCode.UpArrow), next = Input.GetKeyDown(KeyCode.DownArrow);
#endif
            pointer = new Vector2(cursor.x - Screen.width * .5f, Screen.height * .5f - cursor.y) / Scale;
            UpdateResumeHover(emitter);
            if (down && resumeHovered) return true;
            if (down) dragging = -1;
            bool overRow = false;
            for (int row = 0; row < Labels.Length; row++)
            {
                var bar = Bar(row);
                if (!new Rect(-285, bar.y, 570, bar.height).Contains(pointer)) continue;
                overRow = true;
                if (down)
                {
                    selected = row;
                    if (bar.Contains(pointer)) dragging = row;
                }
                break;
            }
            if (dragging >= 0 && (held || down))
            {
                selected = dragging;
                var bar = Bar(dragging);
                SetVolume(Mathf.InverseLerp(bar.xMin, bar.xMax, pointer.x));
            }
            if (!held) dragging = -1;
            UpdateCursor(resumeHovered || overRow || dragging >= 0);
            if (dragging < 0)
            {
                if (prev || next) selected = (selected + (next ? 1 : -1) + Labels.Length) % Labels.Length;
                if (left || right) SetVolume(Mathf.Clamp01(Volume(selected) + (left ? -.05f : .05f)));
            }
            return false;
        }

        public void Draw()
        {
            if (Event.current.type != EventType.Repaint) return;
            ui ??= new GuardianUiTheme();
            var matrix = GUI.matrix;
            var color = GUI.color;
            int depth = GUI.depth;
            try
            {
                float scale = Scale;
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                GUI.depth = -2000;
                float w = Screen.width / scale, h = Screen.height / scale;
                var center = new Vector2(w, h) * .5f;
                float x = center.x, y = center.y;
                var resume = new Rect(center + Resume.position, Resume.size);
                GUI.color = Color.white;
                GuardianUiTheme.Fill(new Rect(0, 0, w, h), new Color(.01f, .03f, .02f, .68f));
                ui.Panel(new Rect(x - 354, y - 253, 708, 506), .98f);
                ui.Label(new Rect(x - 330, y - 223, 660, 55), "Pausa", ui.CenterTitle);
                ui.Divider(new Rect(x - 160, y - 157, 320, 33));
                for (int row = 0; row < Labels.Length; row++)
                {
                    var bar = Bar(row);
                    float sy = y + bar.center.y, value = Volume(row);
                    bool active = selected == row || bar.Contains(pointer);
                    Color tint = active ? GuardianUiTheme.Gold : GuardianUiTheme.Muted;
                    if (active) GuardianUiTheme.Fill(new Rect(x - 303, sy - 23, 606, 46), new Color(.86f, .69f, .4f, .08f));
                    ui.Label(new Rect(x - 280, sy - 20, 158, 44), Labels[row], ui.Heading);
                    ui.Label(new Rect(x + 201, sy - 17, 78, 34), $"{Mathf.RoundToInt(value * 100)} %", ui.RightSmall);
                    ui.Bar(new Rect(x + bar.x, sy - 3, bar.width, 6), value, tint);
                    float knob = x + bar.x + value * bar.width;
                    ui.Image(GuardianUiTheme.Art.Medallion, new Rect(knob - 16, sy - 16, 32, 32), tint);
                    GuardianUiTheme.Fill(new Rect(knob - 4, sy - 6, 8, 12), GuardianUiTheme.Ivory);
                }
                // Apply one transform to the frame, its fill and the text.
                GUI.matrix *= Matrix4x4.TRS(resume.center * (1f - resumeScale), Quaternion.identity,
                    new Vector3(resumeScale, resumeScale, 1f));
                if (resumeHovered && waves.Texture)
                    GUI.DrawTexture(GuardianUiTheme.Fit(GuardianUiTheme.Art.Button, resume), waves.Texture);
                ui.Image(GuardianUiTheme.Art.Button, resume, Color.white);
                ui.Label(resume, "ESC  ·  Reanudar", ui.CenterBody);
            }
            finally { GUI.color = color; GUI.matrix = matrix; GUI.depth = depth; }
        }
    }
}
