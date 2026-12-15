using UnityEngine;

namespace GuardianesDelUmbral
{
    // The Canva sheet contains artwork only. Text remains live, localisable Unity text.
    internal sealed class GuardianUiTheme
    {
        internal enum Art { Frame, Button, ActiveButton, Medallion, Flame, Branch, Lantern, Divider }

        static readonly Rect[] atlasRects =
        {
            new Rect(204.8f, 128f, 1638.4f, 892.9f),
            new Rect(128f, 1157f, 768f, 149.8f),
            new Rect(1152f, 1134f, 768f, 195.8f),
            new Rect(128f, 1440f, 320f, 320f),
            new Rect(640f, 1440f, 182.4f, 320f),
            new Rect(1088f, 1440f, 182.4f, 320f),
            new Rect(1600f, 1440f, 161.6f, 320f),
            new Rect(204.8f, 1820f, 1638.4f, 163.8f)
        };

        internal static readonly Color Ivory = new Color(.96f, .92f, .81f);
        internal static readonly Color Gold = new Color(.86f, .69f, .40f);
        internal static readonly Color Muted = new Color(.75f, .79f, .68f);
        internal static readonly Color Sage = new Color(.65f, .83f, .69f);
        internal static readonly Color Ember = new Color(1f, .52f, .29f);

        // Use the same tip as the lobby theme and the default player cursor.
        static Texture2D normalCursor, hoverCursor;

        internal static void SetCursor(bool interactive)
        {
            if (!normalCursor) normalCursor = Resources.Load<Texture2D>("GuardianUI/PunteroNormal");
            if (interactive && !hoverCursor) hoverCursor = Resources.Load<Texture2D>("GuardianUI/PunteroHover");
            Cursor.SetCursor(interactive && hoverCursor ? hoverCursor : normalCursor, new Vector2(6, 4), CursorMode.Auto);
        }

        readonly Texture2D atlas;
        readonly GUIStyle shadow;
        readonly GUIContent measureContent = new GUIContent();
        readonly float[] sourceX = new float[6], sourceY = new float[6];
        readonly float[] targetX = new float[6], targetY = new float[6];

        internal readonly GUIStyle Small, Body, Heading, Title, Key, Eyebrow;
        internal readonly GUIStyle CenterBody, CenterSmall, CenterHeading, CenterTitle, CenterEyebrow, RightSmall;

        internal GuardianUiTheme()
        {
            atlas = Resources.Load<Texture2D>("GuardianUI/GuardianUiAtlas");
            Font regular = Resources.Load<Font>("GuardianUI/Fonts/PlayfairDisplay-Regular");
            Font semibold = Resources.Load<Font>("GuardianUI/Fonts/PlayfairDisplay-SemiBold");
            Font body = Resources.Load<Font>("GuardianUI/Fonts/LobsterTwo-Regular");
            Small = MakeStyle(body, 18, Muted);
            Body = MakeStyle(body, 22, Ivory);
            Heading = MakeStyle(semibold ? semibold : regular, 28, Ivory);
            Title = MakeStyle(regular, 46, Ivory);
            Eyebrow = MakeStyle(semibold ? semibold : regular, 19, Gold);
            Key = MakeStyle(semibold ? semibold : regular, 23, Ivory, TextAnchor.MiddleCenter);
            CenterBody = MakeStyle(body, 22, Ivory, TextAnchor.MiddleCenter);
            CenterSmall = MakeStyle(body, 18, Muted, TextAnchor.MiddleCenter);
            CenterHeading = MakeStyle(semibold ? semibold : regular, 28, Ivory, TextAnchor.MiddleCenter);
            CenterTitle = MakeStyle(regular, 46, Ivory, TextAnchor.MiddleCenter);
            CenterEyebrow = MakeStyle(semibold ? semibold : regular, 19, Gold, TextAnchor.MiddleCenter);
            RightSmall = MakeStyle(body, 18, Muted, TextAnchor.MiddleRight);
            shadow = new GUIStyle(Body);
        }

        static GUIStyle MakeStyle(Font font, int size, Color color, TextAnchor alignment = TextAnchor.UpperLeft)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                font = font ? font : GUI.skin.font,
                fontSize = size,
                fontStyle = FontStyle.Normal,
                wordWrap = true,
                richText = false,
                alignment = alignment,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
            style.normal.textColor = color;
            return style;
        }

        internal float TextHeight(string text, GUIStyle style, float width)
        {
            measureContent.text = text;
            return style.CalcHeight(measureContent, Mathf.Max(1, width));
        }

        internal void Label(Rect rect, string text, GUIStyle style)
        {
            // A small shadow keeps the HUD readable against the sky and bright foliage.
            shadow.font = style.font;
            shadow.fontSize = style.fontSize;
            shadow.fontStyle = style.fontStyle;
            shadow.alignment = style.alignment;
            shadow.normal.textColor = new Color(.015f, .025f, .018f, .95f);
            // GUI.Label applies the skin's hover color even to the shadow. Keep both passes passive.
            shadow.Draw(new Rect(rect.x + 1, rect.y + 2, rect.width, rect.height), text, false, false, false, false);
            style.Draw(rect, text, false, false, false, false);
        }

        internal static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = previous * color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        void Region(Rect destination, Rect source, Color tint)
        {
            if (!atlas || destination.width <= 0 || destination.height <= 0) return;
            Color previous = GUI.color;
            GUI.color = previous * tint;
            GUI.DrawTextureWithTexCoords(destination, atlas,
                new Rect(source.x / atlas.width, 1f - source.yMax / atlas.height,
                    source.width / atlas.width, source.height / atlas.height), true);
            GUI.color = previous;
        }

        internal static Rect Fit(Art art, Rect box)
        {
            Rect source = atlasRects[(int)art];
            float scale = Mathf.Min(box.width / source.width, box.height / source.height);
            Vector2 size = source.size * scale;
            return new Rect(box.center - size * .5f, size);
        }

        internal void Image(Art art, Rect box, Color tint) => Region(Fit(art, box), atlasRects[(int)art], tint);

        internal void Divider(Rect box, float opacity = .85f)
        {
            Image(Art.Divider, box, new Color(1, 1, 1, opacity));
        }

        static void Axis(float[] cuts, float extent, float edge, float ornament)
        {
            cuts[0] = 0; cuts[1] = edge;
            cuts[2] = (extent - ornament) * .5f;
            cuts[3] = (extent + ornament) * .5f;
            cuts[4] = extent - edge; cuts[5] = extent;
        }

        internal void Panel(Rect rect, float opacity = .94f)
        {
            // Five slices on each axis preserve the four corner details AND the four
            // central diamonds. Only the straight border sections stretch.
            Fill(new Rect(rect.x + 17, rect.y + 17, rect.width - 34, rect.height - 34),
                new Color(.025f, .065f, .053f, opacity));
            if (!atlas)
            {
                Fill(new Rect(rect.x + 17, rect.y + 17, rect.width - 34, 1), Gold);
                Fill(new Rect(rect.x + 17, rect.yMax - 18, rect.width - 34, 1), Gold);
                return;
            }
            Rect source = atlasRects[(int)Art.Frame];
            Axis(sourceX, source.width, 128, 192);
            Axis(sourceY, source.height, 128, 192);
            float detail = Mathf.Min(30, Mathf.Min(rect.width, rect.height) * .25f);
            Axis(targetX, rect.width, detail, detail);
            Axis(targetY, rect.height, detail, detail);
            for (int row = 0; row < 5; row++)
            for (int col = 0; col < 5; col++)
            {
                if (row > 0 && row < 4 && col > 0 && col < 4) continue;
                Region(new Rect(rect.x + targetX[col], rect.y + targetY[row],
                    targetX[col + 1] - targetX[col], targetY[row + 1] - targetY[row]),
                    new Rect(source.x + sourceX[col], source.y + sourceY[row],
                    sourceX[col + 1] - sourceX[col], sourceY[row + 1] - sourceY[row]), Color.white);
            }
        }

        internal void Keycap(Rect rect, string key)
        {
            Image(Art.Medallion, rect, Color.white);
            Label(new Rect(rect.x, rect.y - 1, rect.width, rect.height), key, Key);
        }

        internal void Bar(Rect rect, float progress, Color color)
        {
            Fill(rect, new Color(.12f, .18f, .14f, .9f));
            Fill(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(progress), rect.height), color);
        }
    }
}
