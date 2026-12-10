using System.Windows.Markup;

namespace Tetris.Client.Localization;

/// <summary>
/// Расширение разметки для XAML: <c>Text="{loc:Tr Menu.Solo}"</c> подставляет текст по ключу из Strings.resx.
/// Значение читается один раз при загрузке окна, поэтому язык меняется после перезапуска.
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.Get(Key);
}
