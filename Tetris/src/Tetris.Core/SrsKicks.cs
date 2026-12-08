namespace Tetris.Core;

/// <summary>
/// Таблицы смещений (wall kicks) стандартной системы вращения SRS.
/// При повороте по очереди пробуем смещения из списка и берём первое, при котором фигура не сталкивается.
/// Состояния вращения: 0 — появление, 1 — по часовой (R), 2 — 180°, 3 — против часовой (L).
/// Значения ниже записаны в «математической» системе (Y вверх), как в первоисточниках;
/// при загрузке они переводятся в экранную систему (Y вниз), которой пользуется <see cref="GameState"/>.
/// </summary>
public static class SrsKicks
{
    private static readonly (int X, int Y)[] NoKicks = { (0, 0) };
    private static readonly (int X, int Y)[][] KicksJlstz;
    private static readonly (int X, int Y)[][] KicksI;

    static SrsKicks()
    {
        // Индекс = (состояние «из») * 2 + (по часовой ? 0 : 1).
        KicksJlstz = FlipY(new (int, int)[][]
        {
            new[] { (0, 0), (-1, 0), (-1, 1), (0, -2), (-1, -2) },   // 0 -> R
            new[] { (0, 0), (1, 0), (1, 1), (0, -2), (1, -2) },      // 0 -> L
            new[] { (0, 0), (1, 0), (1, -1), (0, 2), (1, 2) },       // R -> 2
            new[] { (0, 0), (1, 0), (1, -1), (0, 2), (1, 2) },       // R -> 0
            new[] { (0, 0), (1, 0), (1, 1), (0, -2), (1, -2) },      // 2 -> L
            new[] { (0, 0), (-1, 0), (-1, 1), (0, -2), (-1, -2) },   // 2 -> R
            new[] { (0, 0), (-1, 0), (-1, -1), (0, 2), (-1, 2) },    // L -> 0
            new[] { (0, 0), (-1, 0), (-1, -1), (0, 2), (-1, 2) },    // L -> 2
        });

        KicksI = FlipY(new (int, int)[][]
        {
            new[] { (0, 0), (-2, 0), (1, 0), (-2, -1), (1, 2) },     // 0 -> R
            new[] { (0, 0), (-1, 0), (2, 0), (-1, 2), (2, -1) },     // 0 -> L
            new[] { (0, 0), (-1, 0), (2, 0), (-1, 2), (2, -1) },     // R -> 2
            new[] { (0, 0), (2, 0), (-1, 0), (2, 1), (-1, -2) },     // R -> 0
            new[] { (0, 0), (2, 0), (-1, 0), (2, 1), (-1, -2) },     // 2 -> L
            new[] { (0, 0), (1, 0), (-2, 0), (1, -2), (-2, 1) },     // 2 -> R
            new[] { (0, 0), (1, 0), (-2, 0), (1, -2), (-2, 1) },     // L -> 0
            new[] { (0, 0), (-2, 0), (1, 0), (-2, -1), (1, 2) },     // L -> 2
        });
    }

    /// <summary>Смещения (dx, dy) для попытки поворота; dy положителен вниз.</summary>
    public static (int X, int Y)[] Get(PieceKind kind, int fromRotation, bool clockwise)
    {
        if (kind == PieceKind.O) return NoKicks;
        int index = (((fromRotation % 4) + 4) % 4) * 2 + (clockwise ? 0 : 1);
        return kind == PieceKind.I ? KicksI[index] : KicksJlstz[index];
    }

    private static (int X, int Y)[][] FlipY((int X, int Y)[][] table)
    {
        var result = new (int X, int Y)[table.Length][];
        for (int i = 0; i < table.Length; i++)
        {
            result[i] = new (int X, int Y)[table[i].Length];
            for (int j = 0; j < table[i].Length; j++)
                result[i][j] = (table[i][j].X, -table[i][j].Y);
        }
        return result;
    }
}
