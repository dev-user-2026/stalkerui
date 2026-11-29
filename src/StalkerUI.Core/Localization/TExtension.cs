using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace StalkerUI;

/// <summary>XAML-Markup <c>{local:T schluessel}</c>: bindet den Text an die aktuelle Sprache.</summary>
public sealed class TExtension : MarkupExtension
{
    public TExtension() { }
    public TExtension(string key) => Key = key;

    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay };
}
