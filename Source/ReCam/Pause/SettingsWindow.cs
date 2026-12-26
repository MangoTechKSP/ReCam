using System;
using UnityEngine;

namespace ReCam.PauseSupport
{
    internal sealed class SettingsWindow : IDisposable
    {
        const int Width = 410, Height = 161;
        const int PanelRadius = 17, ButtonRadius = 10;
        readonly Settings settings;
        readonly Action save, close;
        readonly GUI.WindowFunction draw;
        readonly Color cyan = new Color(.49f, .92f, .98f);
        readonly Color amber = new Color(1, .78f, .35f);
        Font font;
        readonly GUIContent caption = new GUIContent();
        GUIStyle panel, label, title, button, symbol, status, capture;
        Texture2D shell, normal, hover, active, selected, bars;
        Words text;
        bool paused;
        string shortcut;

        internal Rect Area;
        internal bool Listening;

        internal SettingsWindow(Settings settings, Action save, Action close)
        {
            this.settings = settings;
            this.save = save;
            this.close = close;
            draw = Draw;
            Area = new Rect(Screen.width - Width - 64, 104, Width, Height);
        }

        internal void Bind(KeyCode key, EventModifiers modifiers)
        {
            Listening = false;
            settings.Key = key;
            settings.Modifiers = modifiers;
            shortcut = settings.Shortcut;
            save();
        }

        void Styles()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Microsoft YaHei UI", "Microsoft JhengHei UI",
                "Yu Gothic UI", "Malgun Gothic", "PingFang SC", "Hiragino Sans", "Apple SD Gothic Neo",
                "Noto Sans CJK SC", "Noto Sans CJK JP", "Noto Sans CJK KR", "DejaVu Sans", "Arial" }, 14);
            label = new GUIStyle { font = font, fontSize = 14, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            label.normal.textColor = new Color(.78f,.83f,.89f);
            title = new GUIStyle(label) { fontSize = 17, fontStyle = FontStyle.Bold };
            title.normal.textColor = Color.white;
            status = new GUIStyle(label) { alignment = TextAnchor.MiddleRight };
            shell = Surface(PanelRadius,new Color(.061f,.096f,.135f,.97f),new Color(.30f,.41f,.50f,.93f));
            normal = Surface(ButtonRadius,new Color(.135f,.196f,.254f),new Color(.237f,.311f,.38f));
            hover = Surface(ButtonRadius,new Color(.172f,.282f,.36f),new Color(.37f,.59f,.69f));
            active = Surface(ButtonRadius,new Color(.09f,.25f,.325f),cyan);
            selected = Surface(ButtonRadius,new Color(.068f,.31f,.40f),new Color(.30f,.77f,.87f));
            bars = Surface(2,Color.white,Color.white);
            panel = new GUIStyle { border = Border(PanelRadius) };
            panel.normal.background = shell;
            button = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = 13,
                border = Border(ButtonRadius), padding = new RectOffset(7,7,0,0) };
            button.normal.background = normal;
            button.hover.background = hover;
            button.active.background = active;
            button.focused.background = hover;
            button.normal.textColor = button.hover.textColor = button.active.textColor = button.focused.textColor = Color.white;
            capture = new GUIStyle(button);
            capture.normal.background = selected;
            symbol = new GUIStyle(button) { fontSize=20, padding = new RectOffset(), contentOffset = new Vector2(0,-1) };
            symbol.normal.background = null;
            symbol.normal.textColor = new Color(.76f,.88f,.96f);
            shortcut = settings.Shortcut;
        }

        static RectOffset Border(int radius) => new RectOffset(radius+1,radius+1,radius+1,radius+1);

        // Bake a one-pixel coverage ramp and a fine inner rim. Nine-slicing
        // stretches only the straight edges, so wide translations retain the radius.
        static Texture2D Surface(int radius, Color inside, Color rim)
        {
            int size=2*radius+3;
            var image=new Texture2D(size,size,TextureFormat.RGBA32,false)
                { hideFlags=HideFlags.HideAndDontSave, wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear };
            float center=(size-1)*.5f;
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float dx=Mathf.Max(0,Mathf.Abs(center-x)-1.5f);
                float dy=Mathf.Max(0,Mathf.Abs(center-y)-1.5f);
                float inset=radius-Mathf.Sqrt(dx*dx+dy*dy);
                Color c=Color.Lerp(inside,rim,Mathf.Clamp01(1.5f-inset));
                c.a*=Mathf.Clamp01(inset+.5f);
                image.SetPixel(x,y,c);
            }
            image.Apply(false,true);
            return image;
        }

        internal void Show(int id, Words words, bool frozen)
        {
            if (label == null) Styles();
            text = words;
            paused = frozen;
            Area.x = Mathf.Clamp(Area.x, 0, Mathf.Max(0, Screen.width - Width));
            Area.y = Mathf.Clamp(Area.y, 0, Mathf.Max(0, Screen.height - Height));
            Area = GUI.Window(id, Area, draw, GUIContent.none, GUIStyle.none);
        }

        static void Fill(Rect area, Color color, Texture2D image)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(area, image);
            GUI.color = old;
        }

        void Fit(string value, GUIStyle style, float width, int preferred)
        {
            caption.text=value;
            style.fontSize=preferred;
            while(style.fontSize>11 && style.CalcSize(caption).x>width) --style.fontSize;
        }

        bool Button(Rect area,string value,bool listening=false)
        {
            var style=listening ? capture : button;
            Fit(value,style,area.width,14);
            return GUI.Button(area,caption,style);
        }

        void Label(Rect area, string value, GUIStyle style)
        {
            Fit(value,style,area.width,14);
            GUI.Label(area,caption,style);
        }

        void Draw(int id)
        {
            GUI.Box(new Rect(0,0,Width,Height), GUIContent.none, panel);
            Color accent = paused ? amber : cyan;
            Fill(new Rect(19,17,4,16), accent, bars);
            Fill(new Rect(27,17,4,16), accent, bars);
            GUI.Label(new Rect(42,8,116,34), "EasyPause", title);
            status.normal.textColor = accent;
            Label(new Rect(158,8,194,34), paused ? text.Frozen : text.Live, status);
            if (GUI.Button(new Rect(363,9,32,32), "×",symbol)) close();
            Fill(new Rect(18,49,374,1), new Color(.21f,.29f,.36f),Texture2D.whiteTexture);

            Label(new Rect(18,61,96,36), text.Shortcut,label);
            if (Listening)
            {
                if (Button(new Rect(120,61,272,36), text.Listen, true)) Listening = false;
            }
            else
            {
                if (Button(new Rect(120,61,178,36), shortcut)) Listening = true;
                if (Button(new Rect(306,61,86,36), text.Reset)) Bind(Settings.Default, 0);
            }
            Label(new Rect(18,108,96,36), text.Language,label);
            int delta = 0;
            if (GUI.Button(new Rect(120,108,36,36), "‹",symbol)) delta = -1;
            if (Button(new Rect(162,108,188,36), settings.Language == 0 ? text.Auto : text.Name)) delta = 1;
            if (GUI.Button(new Rect(356,108,36,36), "›",symbol)) delta = 1;
            if (delta != 0)
            {
                Listening = false;
                int n = Words.Codes.Length;
                settings.Language = (settings.Language + delta + n) % n;
                save();
            }
            GUI.DragWindow(new Rect(0,0,356,49));
        }

        internal static Texture2D Icon(bool paused)
        {
            var image = new Texture2D(38,38,TextureFormat.RGBA32,false)
                { name = "EasyPause", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Color ink = paused ? new Color(1,.78f,.35f) : new Color(.67f,.95f,1);
            for (int y = 0; y < 38; y++)
            for (int x = 0; x < 38; x++)
            {
                float dx = Mathf.Abs(x-18.5f), dy = Mathf.Abs(y-18.5f);
                float radius = Mathf.Sqrt(dx*dx + dy*dy);
                float ring = Mathf.Clamp01(1.65f - Mathf.Abs(radius-15));
                float bx=dx-4.35f, by=Mathf.Max(dy-5.2f,0);
                float stroke=Mathf.Clamp01(2.55f-Mathf.Sqrt(bx*bx+by*by));
                Color color=ink;
                color.a=Mathf.Max(ring,stroke);
                image.SetPixel(x,y,color);
            }
            image.Apply(false,true);
            return image;
        }

        public void Dispose()
        {
            if (font) UnityEngine.Object.Destroy(font);
            if (shell) UnityEngine.Object.Destroy(shell);
            if (normal) UnityEngine.Object.Destroy(normal);
            if (hover) UnityEngine.Object.Destroy(hover);
            if (active) UnityEngine.Object.Destroy(active);
            if (selected) UnityEngine.Object.Destroy(selected);
            if (bars) UnityEngine.Object.Destroy(bars);
        }
    }
}
