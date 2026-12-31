using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Html;

namespace LaravelDotnet.Support;

public class HtmlString(string? html = "") : IHtmlable, IHtmlContent
{
    protected string? Html { get; set; } = html;
    public virtual string? ToHtml() => Html;
    public virtual bool IsEmpty() => string.IsNullOrEmpty(Html);
    public virtual bool IsNotEmpty() => !IsEmpty();
    public override string ToString() => ToHtml() ?? "";
    public void WriteTo(TextWriter writer, HtmlEncoder encoder) => new Microsoft.AspNetCore.Html.HtmlString(ToHtml()).WriteTo(writer, encoder);
}
