namespace Tetris.Core;

/// <summary>
/// Автоповтор удерживаемых клавиш, привязанный к тикам игры (а не к настройкам Windows):
/// движение влево/вправо — с задержкой DAS и затем повтором ARR, мягкий сброс — равномерно.
/// Первое нажатие вызывающий код добавляет сам; этот класс добавляет только повторы.
/// Живёт в Core, потому что не зависит от WPF и покрыт тестами; так же его сможет использовать любой другой клиент.
/// </summary>
public sealed class InputRepeater
{
    public const int DasTicks = 10;       // ≈ 167 мс до начала автоповтора
    public const int ArrTicks = 2;        // ≈ 33 мс между повторами движения
    public const int SoftDropTicks = 2;   // мягкий сброс: одна клетка за 2 тика

    private bool _left;
    private bool _right;
    private bool _down;
    private PlayerAction _horizontal = PlayerAction.None;
    private int _horizontalTimer;
    private int _downTimer;

    public void Reset()
    {
        _left = _right = _down = false;
        _horizontal = PlayerAction.None;
        _horizontalTimer = 0;
        _downTimer = 0;
    }

    public void Press(PlayerAction action)
    {
        switch (action)
        {
            case PlayerAction.MoveLeft:
                _left = true;
                _horizontal = PlayerAction.MoveLeft;
                _horizontalTimer = 0;
                break;
            case PlayerAction.MoveRight:
                _right = true;
                _horizontal = PlayerAction.MoveRight;
                _horizontalTimer = 0;
                break;
            case PlayerAction.SoftDrop:
                _down = true;
                _downTimer = 0;
                break;
        }
    }

    public void Release(PlayerAction action)
    {
        switch (action)
        {
            case PlayerAction.MoveLeft:
                _left = false;
                if (_horizontal == PlayerAction.MoveLeft) SwitchHorizontal();
                break;
            case PlayerAction.MoveRight:
                _right = false;
                if (_horizontal == PlayerAction.MoveRight) SwitchHorizontal();
                break;
            case PlayerAction.SoftDrop:
                _down = false;
                break;
        }
    }

    /// <summary>Вызывается один раз за тик; при необходимости добавляет повторные вводы в список.</summary>
    public void Update(List<PlayerAction> output)
    {
        if (_horizontal != PlayerAction.None)
        {
            _horizontalTimer++;
            if (_horizontalTimer >= DasTicks && (_horizontalTimer - DasTicks) % ArrTicks == 0)
                output.Add(_horizontal);
        }

        if (_down)
        {
            _downTimer++;
            if (_downTimer % SoftDropTicks == 0)
                output.Add(PlayerAction.SoftDrop);
        }
    }

    // Отпустили активное направление: если вторая клавиша всё ещё зажата, продолжаем в её сторону (с новой задержкой).
    private void SwitchHorizontal()
    {
        _horizontal = _right ? PlayerAction.MoveRight : _left ? PlayerAction.MoveLeft : PlayerAction.None;
        _horizontalTimer = 0;
    }
}
