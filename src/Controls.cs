// The colors and the small controls of the window: light, level meter, volume slider, choice of three.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PontSon
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(18, 20, 26);
        public static readonly Color Card = Color.FromArgb(28, 31, 40);
        public static readonly Color Border = Color.FromArgb(60, 66, 82);
        public static readonly Color Ink = Color.FromArgb(238, 240, 245);
        public static readonly Color Soft = Color.FromArgb(160, 167, 182);
        public static readonly Color Gray = Color.FromArgb(92, 99, 115);
        public static readonly Color Green = Color.FromArgb(62, 207, 142);
        public static readonly Color Yellow = Color.FromArgb(245, 190, 75);
        public static readonly Color Red = Color.FromArgb(255, 107, 107);
        public static readonly Color Blue = Color.FromArgb(86, 140, 255);

        public const ControlStyles Painted =
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint;
    }

    /// <summary>Windows paints the words of a disabled flat button almost black: unreadable here.</summary>
    class ClearButton : Button
    {
        const TextFormatFlags Centered =
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Enabled) return;
            using (var brush = new SolidBrush(Theme.Card)) e.Graphics.FillRectangle(brush, 2, 2, Width - 4, Height - 4);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Theme.Gray, Centered);
        }
    }

    /// <summary>A round light.</summary>
    class Dot : Control
    {
        Color color = Theme.Gray;

        public Dot()
        {
            SetStyle(Theme.Painted, true);
            TabStop = false;
        }

        public Color Color
        {
            set
            {
                if (color == value) return;
                color = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(color)) e.Graphics.FillEllipse(brush, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>A sound level from -60 dB to 0 dB. It rises at once and falls slowly.</summary>
    class Meter : Control
    {
        const int Blocks = 42, FirstYellow = 36;
        static readonly Color Unlit = Color.FromArgb(46, 51, 64);
        float shown;

        public Meter()
        {
            SetStyle(Theme.Painted, true);
            TabStop = false;
        }

        public float Level
        {
            set
            {
                float x = (float)Math.Max(0, Math.Min(1, (Peak.Db(value) + 60) / 60));
                x = Math.Max(x, shown - 0.03f);
                if (Math.Abs(x - shown) <= 0.002f) return;
                shown = x;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float width = Width / (float)Blocks;
            float gap = Math.Max(1.5f, width * 0.25f);
            for (int i = 0; i < Blocks; i++)
            {
                bool lit = shown * Blocks > i;
                Color color = !lit ? Unlit : i < FirstYellow ? Theme.Green : Theme.Yellow;
                using (var brush = new SolidBrush(color)) e.Graphics.FillRectangle(brush, i * width, 0, width - gap, Height);
            }
        }
    }

    /// <summary>A volume from -20 dB to +20 dB. The middle is "as is", all the way left is silence.</summary>
    class Slider : Control
    {
        const float Middle = 0.5f;
        const int Inset = 8;
        static readonly Color Rail = Color.FromArgb(70, 77, 96);
        float value = Middle;

        public event Action<float> Changed;

        public Slider()
        {
            SetStyle(Theme.Painted | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
        }

        void Set(float place)
        {
            place = Math.Max(0, Math.Min(1, place));
            if (Math.Abs(place - Middle) < 0.04f) place = Middle;
            value = place;
            Invalidate();
            if (Changed != null) Changed(place <= 0 ? 0 : (float)Math.Pow(10, (place - Middle) * 40 / 20));
        }

        void SetFromMouse(int x) { Set((x - (float)Inset) / (Width - 2 * Inset)); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            SetFromMouse(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) SetFromMouse(e.X);
        }

        protected override bool IsInputKey(Keys key)
        {
            return key == Keys.Left || key == Keys.Right || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) Set(value - 0.05f);
            if (e.KeyCode == Keys.Right) Set(value + 0.05f);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int y = Height / 2, x = Inset + (int)((Width - 2 * Inset) * value);
            using (var pen = new Pen(Rail, 3))
            {
                e.Graphics.DrawLine(pen, Inset, y, Width - Inset, y);
                e.Graphics.DrawLine(pen, Width / 2, y - 5, Width / 2, y + 5);
            }
            using (var brush = new SolidBrush(Focused ? Theme.Blue : Theme.Ink)) e.Graphics.FillEllipse(brush, x - 7, y - 7, 14, 14);
        }
    }

    /// <summary>Buttons side by side, one of them selected.</summary>
    class Choice : Panel
    {
        readonly RadioButton[] items;

        public event Action<int> Changed;

        public Choice(params string[] names)
        {
            items = new RadioButton[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var item = new RadioButton
                {
                    Text = names[i],
                    Appearance = Appearance.Button,
                    FlatStyle = FlatStyle.Flat,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Cursor = Cursors.Hand,
                    UseMnemonic = false,
                    AutoCheck = false,
                    Font = new Font("Segoe UI", 9f)
                };
                item.FlatAppearance.BorderColor = Theme.Border;
                item.FlatAppearance.CheckedBackColor = Color.FromArgb(58, 78, 128);
                item.Click += (s, e) =>
                {
                    Selected = index;
                    if (Changed != null) Changed(index);
                };
                items[i] = item;
                Controls.Add(item);
            }
        }

        public int Selected
        {
            set
            {
                for (int i = 0; i < items.Length; i++)
                    if (items[i].Checked != (i == value)) items[i].Checked = i == value;
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            if (items == null) return; // Windows Forms asks for a layout before the constructor is done
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null) items[i].Bounds = new Rectangle(i * Width / items.Length, 0, Width / items.Length - 4, Height);
        }
    }
}
