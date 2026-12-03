using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ZapperRadio.ViewModels;

namespace ZapperRadio;

/// <summary>Picks the template for a line of the track history by its kind.</summary>
public sealed partial class HistoryRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Heading { get; set; }

    public DataTemplate? Zap { get; set; }

    public DataTemplate? Stretch { get; set; }

    public DataTemplate? Song { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        HistoryHeadingRow => Heading,
        HistoryZapRow => Zap,
        HistoryStretchRow => Stretch,
        _ => Song,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
