using System.Drawing;

namespace SnakeGame.Core;

/// <summary>
/// Immutable 2D integer grid coordinate with direction and distance helpers.
/// </summary>
public readonly record struct GridPoint(int X, int Y)
{
    public static GridPoint operator +(GridPoint a, GridPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static GridPoint operator -(GridPoint a, GridPoint b) => new(a.X - b.X, a.Y - b.Y);

    public int ManhattanDistance(GridPoint other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);

    public PointF ToPointF(float cellSize) => new(X * cellSize, Y * cellSize);

    public PointF ToCenterPointF(float cellSize) => new((X + 0.5f) * cellSize, (Y + 0.5f) * cellSize);

    public static GridPoint FromDirection(Direction dir) => dir switch
    {
        Direction.Up => new(0, -1),
        Direction.Down => new(0, 1),
        Direction.Left => new(-1, 0),
        Direction.Right => new(1, 0),
        _ => new(1, 0)
    };

    public static bool IsOpposite(Direction a, Direction b) => (a, b) switch
    {
        (Direction.Up, Direction.Down) => true,
        (Direction.Down, Direction.Up) => true,
        (Direction.Left, Direction.Right) => true,
        (Direction.Right, Direction.Left) => true,
        _ => false
    };

    public static Direction[] AllDirections { get; } =
    [
        Direction.Up,
        Direction.Right,
        Direction.Down,
        Direction.Left
    ];
}
