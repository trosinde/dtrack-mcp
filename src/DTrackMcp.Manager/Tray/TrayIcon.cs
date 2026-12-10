using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace DTrackMcp.Manager.Tray;

/// <summary>Tray icon states from the UI proposal.</summary>
public enum TrayState
{
    /// <summary>All connections OK.</summary>
    Running,

    /// <summary>Approval waiting or an API key expires soon (yellow dot).</summary>
    Attention,

    /// <summary>An connection unreachable or its API key rejected (red dot).</summary>
    Error,

    /// <summary>All calls rejected (grey with pause bars).</summary>
    Stopped,
}

/// <summary>Notification-area icon; a click shows the menu, a double-click opens the Manager.</summary>
public sealed class TrayIcon : IDisposable
{
    public const string AppName = "DTrack MCP Manager";

    private readonly Forms.NotifyIcon _icon = new();
    private Icon? _current;

    public TrayIcon()
    {
        _icon.Text = AppName;
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button is Forms.MouseButtons.Right or Forms.MouseButtons.Left)
            {
                MenuRequested?.Invoke(this, EventArgs.Empty);
            }
        };
        _icon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
        };
        _icon.BalloonTipClicked += (_, _) => BalloonClicked?.Invoke(this, EventArgs.Empty);
        SetStatus(TrayState.Running, AppName);
        _icon.Visible = true;
    }

    public event EventHandler? OpenRequested;

    public event EventHandler? MenuRequested;

    public event EventHandler? BalloonClicked;

    public void SetStatus(TrayState state, string tooltip)
    {
        var old = _current;
        _current = CreateIcon(state, 32, tray: true);
        _icon.Icon = _current;
        _icon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
        if (old is not null)
        {
            DestroyIcon(old.Handle);
            old.Dispose();
        }
    }

    public void ShowBalloon(string title, string text, bool warning) =>
        _icon.ShowBalloonTip(8000, title, text, warning ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);

    /// <summary>
    /// The logo: a violet hexagon (a component) holding the product tree, one leaf green (an assessed
    /// release). Hexagon and colour keep it apart from the square SonarQube MCP icon in the tray. The tray
    /// variant is the simplified 16 px glyph (hexagon and three dots) with a status dot (yellow, red), or
    /// grey with pause bars when stopped.
    /// </summary>
    public static Icon CreateIcon(TrayState state, int size, bool tray)
    {
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            var s = size / 24f;
            var tile = state == TrayState.Stopped ? Color.FromArgb(0x8A, 0x90, 0x9C) : Color.FromArgb(0x6B, 0x3F, 0xD4);
            var leaf = Color.FromArgb(0x7F, 0xE3, 0xB4);
            using (var bg = new SolidBrush(tile))
            {
                g.FillPolygon(bg, Hexagon(s, tray ? 11.3f : 10.8f));
            }

            void Dot(float cx, float cy, float r, Color color)
            {
                using var b = new SolidBrush(color);
                g.FillEllipse(b, (cx - r) * s, (cy - r) * s, 2 * r * s, 2 * r * s);
            }

            if (state == TrayState.Stopped)
            {
                using var bar = new SolidBrush(Color.White);
                g.FillRectangle(bar, 9 * s, 8 * s, 2.2f * s, 8 * s);
                g.FillRectangle(bar, 12.8f * s, 8 * s, 2.2f * s, 8 * s);
            }
            else if (tray)
            {
                Dot(12, 6.9f, 3.2f, Color.White);
                Dot(7.4f, 16.6f, 3.2f, Color.White);
                Dot(16.6f, 16.6f, 3.2f, leaf);
            }
            else
            {
                using var pen = new Pen(Color.White, 1.4f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(pen, [new PointF(12 * s, 9.2f * s), new PointF(12 * s, 12 * s)]);
                g.DrawLines(pen, [new PointF(7.8f * s, 14.3f * s), new PointF(7.8f * s, 12 * s), new PointF(16.2f * s, 12 * s), new PointF(16.2f * s, 14.3f * s)]);
                Dot(12, 7.4f, 2.3f, Color.White);
                Dot(7.8f, 16.2f, 2.3f, Color.White);
                Dot(16.2f, 16.2f, 2.3f, leaf);
            }

            if (state is TrayState.Attention or TrayState.Error)
            {
                var color = state == TrayState.Attention ? Color.FromArgb(0xE3, 0xB1, 0x00) : Color.FromArgb(0xC4, 0x2B, 0x1C);
                using var dot = new SolidBrush(color);
                using var ring = new Pen(Color.White, 1.2f * s);
                g.FillEllipse(dot, 16 * s, 0, 8 * s, 8 * s);
                g.DrawEllipse(ring, 16 * s, 0, 8 * s, 8 * s);
            }
        }

        return Icon.FromHandle(bmp.GetHicon());
    }

    public static BitmapSource WindowIcon()
    {
        var icon = CreateIcon(TrayState.Running, 32, tray: false);
        try
        {
            return Imaging.CreateBitmapSourceFromHIcon(icon.Handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        finally
        {
            DestroyIcon(icon.Handle);
            icon.Dispose();
        }
    }

    /// <summary>A pointy-top hexagon centred in the 24-unit grid.</summary>
    private static PointF[] Hexagon(float s, float r)
    {
        var points = new PointF[6];
        for (var i = 0; i < 6; i++)
        {
            var angle = Math.PI / 180 * (60 * i - 90);
            points[i] = new PointF((float)(12 + r * Math.Cos(angle)) * s, (float)(12 + r * Math.Sin(angle)) * s);
        }

        return points;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        if (_current is not null)
        {
            DestroyIcon(_current.Handle);
            _current.Dispose();
        }
    }
}
