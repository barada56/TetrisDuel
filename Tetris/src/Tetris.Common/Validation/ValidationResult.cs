namespace Tetris.Common.Validation;

/// <summary>Результат проверки: пустой список ошибок означает, что данные корректны.</summary>
public sealed class ValidationResult
{
    private readonly List<string> _errors = new();

    public bool IsValid => _errors.Count == 0;

    public IReadOnlyList<string> Errors => _errors;

    public void Add(string error) => _errors.Add(error);

    public override string ToString() => IsValid ? "OK" : string.Join("; ", _errors);
}
