namespace Tetris.Core;

/// <summary>
/// Формы фигур во всех 4 поворотах. Храним как квадратные матрицы bool:
/// true = клетка занята. Состояние 0 — стандартное положение появления по SRS
/// (T «носиком вверх» и т.д.), состояния 1, 2, 3 — повороты по часовой стрелке.
/// Смещения при поворотах у стен (wall kicks) лежат в SrsKicks.
/// </summary>
public static class PieceDefinitions
{
    // [индекс фигуры = (int)kind - 1][поворот 0..3] -> матрица
    private static readonly bool[][][,] Rotations;

    static PieceDefinitions()
    {
        Rotations = new bool[7][][,]
        {
            BuildRotations(M("....",
                             "####",
                             "....",
                             "....")),           // I
            BuildRotations(M("##",
                             "##")),              // O (вращается в себя)
            BuildRotations(M(".#.",
                             "###",
                             "...")),             // T
            BuildRotations(M(".##",
                             "##.",
                             "...")),             // S
            BuildRotations(M("##.",
                             ".##",
                             "...")),             // Z
            BuildRotations(M("#..",
                             "###",
                             "...")),             // J
            BuildRotations(M("..#",
                             "###",
                             "...")),             // L
        };
    }

    /// <summary>Матрица фигуры kind в повороте rotation (0..3).</summary>
    public static bool[,] Matrix(PieceKind kind, int rotation)
        => Rotations[(int)kind - 1][((rotation % 4) + 4) % 4];

    /// <summary>Размер квадратной матрицы фигуры (2, 3 или 4).</summary>
    public static int Size(PieceKind kind) => Matrix(kind, 0).GetLength(0);

    // Матрица из строк, '#' = занятая клетка. Индексация внутри: [x, y].
    private static bool[,] M(params string[] rows)
    {
        int h = rows.Length;
        int w = rows[0].Length;
        var m = new bool[w, h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                m[x, y] = rows[y][x] == '#';
        return m;
    }

    // Генерируем повороты 1..3 поворотом предыдущего по часовой стрелке.
    private static bool[][,] BuildRotations(bool[,] spawn)
    {
        var result = new bool[4][,];
        result[0] = spawn;
        for (int r = 1; r < 4; r++)
            result[r] = RotateCw(result[r - 1]);
        return result;
    }

    // Поворот по часовой стрелке (экран: ось Y вниз). Индексация матриц [x, y]:
    // клетка (x, y) переходит в (n-1-y, x).
    private static bool[,] RotateCw(bool[,] m)
    {
        int n = m.GetLength(0);
        var r = new bool[n, n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                r[n - 1 - y, x] = m[x, y];
        return r;
    }
}
