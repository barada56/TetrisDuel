using System.Windows;
using System.Windows.Media;
using Tetris.Core;

namespace Tetris.Client.Rendering;

/// <summary>Кисти для рисования доски, взятые из ресурсов текущей темы (создаются один раз и замораживаются).</summary>
public sealed class ThemeBrushes
{
    private readonly Dictionary<PieceKind, SolidColorBrush> _pieces = new();

    private ThemeBrushes(SolidColorBrush gridCell, SolidColorBrush cellStroke)
    {
        GridCell = gridCell;
        CellStroke = cellStroke;
    }

    public SolidColorBrush GridCell { get; }

    public SolidColorBrush CellStroke { get; }

    public SolidColorBrush Piece(PieceKind kind) => _pieces[kind];

    public static ThemeBrushes Load(FrameworkElement owner)
    {
        var brushes = new ThemeBrushes(
            Freeze((Color)owner.FindResource("GridCellColor")),
            Freeze((Color)owner.FindResource("CellStrokeColor")));

        foreach (PieceKind kind in Enum.GetValues(typeof(PieceKind)))
            brushes._pieces[kind] = Freeze((Color)owner.FindResource($"Piece{kind}Color"));

        return brushes;
    }

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
