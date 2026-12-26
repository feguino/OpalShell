using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;
using OpalShell.Core;

namespace OpalShell.SettingsUI;

/// <summary>A text by its name in languages/en.json, for XAML: {local:Word settings.theme}. It follows a change of language.</summary>
public sealed class WordExtension(string name) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => LiveWords.Bind(name).ProvideValue(serviceProvider);
}

sealed class LiveWords : INotifyPropertyChanged
{
    public static readonly LiveWords All = new();

    public string this[string name] => Words.Of(name);
    public event PropertyChangedEventHandler? PropertyChanged;

    public static Binding Bind(string name) => new($"[{name}]") { Source = All, Mode = BindingMode.OneWay };

    /// <summary>Shows every bound text again.</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new(Binding.IndexerName));
}
