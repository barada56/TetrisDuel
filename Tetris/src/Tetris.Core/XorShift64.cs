namespace Tetris.Core;

/// <summary>
/// Собственный детерминированный ГПСЧ (xorshift64*).
/// Не используем System.Random, чтобы симуляция на клиенте и сервере
/// давала абсолютно одинаковую последовательность при одинаковом seed.
/// </summary>
public sealed class XorShift64
{
    private ulong _state;

    public XorShift64(ulong seed)
    {
        // seed == 0 зациклил бы генератор — подставляем константу (золотое сечение).
        _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;
    }

    public ulong Next()
    {
        ulong x = _state;
        x ^= x << 13;
        x ^= x >> 7;
        x ^= x << 17;
        _state = x;
        return x;
    }

    /// <summary>Целое в диапазоне [0, maxExclusive).</summary>
    public int Next(int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExclusive);
        return (int)(Next() % (ulong)maxExclusive);
    }
}
