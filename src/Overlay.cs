using System.Drawing.Drawing2D;
using System.Drawing.Text;
using static KeySwitcher.Native;

namespace KeySwitcher;

/// <summary>Small click-through popup that shows the new language. Never takes focus.</summary>
internal sealed class Overlay : Form
{
    readonly System.Windows.Forms.Timer _hide = new();
    string _code = "", _name = "";

    public Overlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(32, 32, 32);
        ForeColor = Color.White;
        Opacity = 0.92;
        DoubleBuffered = true;
        _hide.Tick += (_, _) => { _hide.Stop(); Hide(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    public void ShowLayout(string code, string name, OverlayPosition pos, int durationMs, IntPtr foreground)
    {
        _code = code;
        _name = name;

        float scale = DeviceDpi / 96f;
        int w = (int)(190 * scale), h = (int)(string.IsNullOrEmpty(name) ? 80 * scale : 100 * scale);

        var screen = pos == OverlayPosition.Cursor || foreground == IntPtr.Zero
            ? Screen.FromPoint(Cursor.Position)
            : Screen.FromHandle(foreground);
        var wa = screen.WorkingArea;

        int x, y;
        switch (pos)
        {
            case OverlayPosition.Cursor:
                var p = Cursor.Position;
                x = Math.Clamp(p.X + (int)(16 * scale), wa.Left, wa.Right - w);
                y = Math.Clamp(p.Y + (int)(20 * scale), wa.Top, wa.Bottom - h);
                break;
            case OverlayPosition.BottomCenter:
                x = wa.Left + (wa.Width - w) / 2;
                y = wa.Bottom - h - (int)(90 * scale);
                break;
            default:
                x = wa.Left + (wa.Width - w) / 2;
                y = wa.Top + (wa.Height - h) / 2;
                break;
        }

        Bounds = new Rectangle(x, y, w, h);
        using (var path = RoundedRect(new RectangleF(0, 0, w, h), 14 * scale))
        {
            var old = Region;
            Region = new Region(path);
            old?.Dispose();
        }

        if (!Visible) Show();
        SetWindowPos(Handle, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        Invalidate();

        _hide.Stop();
        _hide.Interval = durationMs;
        _hide.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float scale = DeviceDpi / 96f;
        var r = ClientRectangle;
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        bool hasName = !string.IsNullOrEmpty(_name);
        using var big = new Font("Segoe UI Semibold", 38 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        var codeRect = hasName ? new RectangleF(0, 4 * scale, r.Width, r.Height * 0.62f) : (RectangleF)r;
        g.DrawString(_code, big, Brushes.White, codeRect, sf);

        if (hasName)
        {
            using var small = new Font("Segoe UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            using var gray = new SolidBrush(Color.FromArgb(200, 200, 200));
            var nameRect = new RectangleF(8 * scale, r.Height * 0.60f, r.Width - 16 * scale, r.Height * 0.32f);
            sf.Trimming = StringTrimming.EllipsisCharacter;
            sf.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(_name, small, gray, nameRect, sf);
        }
    }

    internal static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _hide.Dispose(); Region?.Dispose(); }
        base.Dispose(disposing);
    }
}
