using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Tetris.Core;

namespace Tetris.Client.Rendering;

/// <summary>
/// Рисует игровое поле на Canvas. Один и тот же код рисует и свою доску (крупно), и доску соперника (мелко):
/// размер клетки передаётся параметром.
/// </summary>
public static class BoardRenderer
{
    private const int VisibleRows = GameState.Height - GameState.HiddenRows;

    public static void DrawBoard(Canvas canvas, GameState game, double cell, ThemeBrushes brushes, bool showGhost)
    {
        canvas.Children.Clear();

        DrawGrid(canvas, cell, brushes);

        for (int y = 0; y < VisibleRows; y++)
        {
            for (int x = 0; x < GameState.Width; x++)
            {
                int value = game.GetCell(x, y);
                if (value != 0)
                    AddCell(canvas, x, y, cell, brushes.Piece((PieceKind)value), brushes.CellStroke, filled: true);
            }
        }

        if (game.IsGameOver)
            return;

        var piece = game.CurrentView;

        if (showGhost && game.CurrentGhostY != piece.Y)
            DrawPiece(canvas, piece.Kind, piece.Rotation, piece.X, game.CurrentGhostY - GameState.HiddenRows, cell, brushes, ghost: true);

        DrawPiece(canvas, piece.Kind, piece.Rotation, piece.X, piece.Y - GameState.HiddenRows, cell, brushes, ghost: false);
    }

    /// <summary>Рисует одну фигуру по центру Canvas (для блоков «Далее» и «Запас»).</summary>
    public static void DrawPreview(Canvas canvas, PieceKind? kind, double cell, ThemeBrushes brushes)
    {
        canvas.Children.Clear();
        if (kind is null) return;

        bool[,] matrix = PieceDefinitions.Matrix(kind.Value, 0);
        int size = matrix.GetLength(0);

        // Центрируем по реальным границам фигуры, а не по всей матрице.
        int minX = size, maxX = -1, minY = size, maxY = -1;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (!matrix[x, y]) continue;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }

        double offsetX = (canvas.Width - (maxX - minX + 1) * cell) / 2;
        double offsetY = (canvas.Height - (maxY - minY + 1) * cell) / 2;

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                if (!matrix[x, y]) continue;

                var rectangle = new Rectangle
                {
                    Width = cell - 2,
                    Height = cell - 2,
                    RadiusX = 3,
                    RadiusY = 3,
                    Fill = brushes.Piece(kind.Value)
                };
                Canvas.SetLeft(rectangle, offsetX + (x - minX) * cell);
                Canvas.SetTop(rectangle, offsetY + (y - minY) * cell);
                canvas.Children.Add(rectangle);
            }
        }
    }

    private static void DrawGrid(Canvas canvas, double cell, ThemeBrushes brushes)
    {
        for (int y = 0; y < VisibleRows; y++)
        {
            for (int x = 0; x < GameState.Width; x++)
            {
                var rectangle = new Rectangle { Width = cell - 1, Height = cell - 1, Fill = brushes.GridCell };
                Canvas.SetLeft(rectangle, x * cell);
                Canvas.SetTop(rectangle, y * cell);
                canvas.Children.Add(rectangle);
            }
        }
    }

    private static void DrawPiece(Canvas canvas, PieceKind kind, int rotation, int x, int y,
        double cell, ThemeBrushes brushes, bool ghost)
    {
        bool[,] matrix = PieceDefinitions.Matrix(kind, rotation);
        int size = matrix.GetLength(0);

        for (int dy = 0; dy < size; dy++)
        {
            for (int dx = 0; dx < size; dx++)
            {
                if (!matrix[dx, dy]) continue;

                int drawX = x + dx;
                int drawY = y + dy;
                if (drawY < 0 || drawY >= VisibleRows || drawX < 0 || drawX >= GameState.Width) continue;

                AddCell(canvas, drawX, drawY, cell,
                    ghost ? brushes.Piece(kind) : brushes.Piece(kind),
                    brushes.CellStroke,
                    filled: !ghost);
            }
        }
    }

    private static void AddCell(Canvas canvas, int x, int y, double cell,
        SolidColorBrush color, SolidColorBrush stroke, bool filled)
    {
        var rectangle = new Rectangle
        {
            Width = cell - 2,
            Height = cell - 2,
            RadiusX = 3,
            RadiusY = 3,
        };

        if (filled)
        {
            rectangle.Fill = color;
            rectangle.Stroke = stroke;
            rectangle.StrokeThickness = 0.5;
        }
        else
        {
            // «Призрак»: только контур.
            rectangle.Fill = Brushes.Transparent;
            rectangle.Stroke = color;
            rectangle.StrokeThickness = 1.5;
            rectangle.Opacity = 0.7;
        }

        Canvas.SetLeft(rectangle, x * cell + 1);
        Canvas.SetTop(rectangle, y * cell + 1);
        canvas.Children.Add(rectangle);
    }
}
