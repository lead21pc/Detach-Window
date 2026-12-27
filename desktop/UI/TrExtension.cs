using Avalonia.Markup.Xaml;
using FoldCall.Core;

namespace FoldCall.UI;

/// <summary>A text in XAML that is shown in the chosen language: <c>Content="{ui:Tr 'Date modified'}"</c>.</summary>
public sealed class TrExtension(string text) : MarkupExtension
{
    public string Text { get; } = text;

    public override object ProvideValue(IServiceProvider serviceProvider) => Texts.Tr(Text);
}
