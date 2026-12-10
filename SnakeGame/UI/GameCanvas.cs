using System.Drawing;
using System.Windows.Forms;

namespace SnakeGame.UI;

/// <summary>
/// Flicker-free double-buffered WinForms game surface with full directional key capture.
/// </summary>
public sealed class GameCanvas : Control
{
    public event Action<Graphics, Size>? RenderFrame;
    public event Action<PointF>? PointerMoved;
    public event Action<PointF, bool>? PointerClicked;

    public GameCanvas()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        DoubleBuffered = true;
        BackColor = Color.FromArgb(10, 14, 24);
        TabStop = true;
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return (keyData & Keys.KeyCode) switch
        {
            Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Space or Keys.Enter or Keys.Tab => true,
            _ => base.IsInputKey(keyData)
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        RenderFrame?.Invoke(e.Graphics, ClientSize);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PointerMoved?.Invoke(new PointF(e.X, e.Y));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button == MouseButtons.Left)
        {
            PointerClicked?.Invoke(new PointF(e.X, e.Y), false);
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left)
        {
            PointerClicked?.Invoke(new PointF(e.X, e.Y), true);
        }
    }
}
