using System.Windows.Markup;
using OpenGepa.Update;

namespace OpenGepa;

[MarkupExtensionReturnType(typeof(string))]
public sealed class TextExtension(string text) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => UiText.Get(text);
}
