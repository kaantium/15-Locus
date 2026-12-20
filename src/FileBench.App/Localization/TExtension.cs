using System.Windows.Data;
using System.Windows.Markup;

namespace FileBench.App.Localization;

/// <summary>{l:T Key} or {l:T Key, Upper=True}.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension(string key) : MarkupExtension
{
    public bool Upper { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(Upper ? $"Upper[{key}]" : $"[{key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay }
            .ProvideValue(serviceProvider);
}
