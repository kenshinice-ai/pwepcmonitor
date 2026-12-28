using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using Pwe.PcMonitor.Services;

namespace Pwe.PcMonitor.Controls;

/// <summary>Interface text in XAML: Text="{controls:T 'Optimize memory'}". It follows a change of language at once.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension(string text) : MarkupExtension, IValueConverter
{
    [ConstructorArgument("text")]
    public string Text { get; } = text;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(Localizer.IsChinese)) { Source = Localizer.Current, Mode = BindingMode.OneWay, Converter = this }.ProvideValue(serviceProvider);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Localizer.T(Text);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
