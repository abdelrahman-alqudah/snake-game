using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SnakeGame.Rendering;

/// <summary>
/// Generates a crisp procedural vector viper icon for the WinForms window and taskbar.
/// </summary>
public static class IconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon CreateViperIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new LinearGradientBrush(
            new Rectangle(1, 1, 30, 30),
            Color.FromArgb(12, 20, 38),
            Color.FromArgb(22, 42, 76),
            45f);
        using var bgPath = CreateRoundedRect(new RectangleF(1, 1, 30, 30), 7f);
        g.FillPath(bgBrush, bgPath);

        using var borderPen = new Pen(Color.FromArgb(0, 229, 255), 1.8f);
        g.DrawPath(borderPen, bgPath);

        // Stylized coiled viper body + glowing eyes
        using var bodyPen = new Pen(Color.FromArgb(0, 235, 175), 5.2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        g.DrawLines(bodyPen, [
            new PointF(7, 23),
            new PointF(15, 23),
            new PointF(21, 17),
            new PointF(11, 13),
            new PointF(18, 8),
            new PointF(24, 10)
        ]);

        using var eyeBrush = new SolidBrush(Color.FromArgb(255, 240, 90));
        g.FillEllipse(eyeBrush, 22f, 8.2f, 2.6f, 2.6f);

        using var tonguePen = new Pen(Color.FromArgb(255, 70, 110), 1.4f);
        g.DrawLine(tonguePen, 26f, 10.5f, 29f, 10.5f);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
