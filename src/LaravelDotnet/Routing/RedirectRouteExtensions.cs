using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Routing;

public static class RedirectRouteExtensions
{
    public static RouteHandlerBuilder MapLaravelPermanentRedirect(this IEndpointRouteBuilder endpoints,
        string uri, string destination) => endpoints.MapLaravelRedirect(uri, destination, 301);

    public static RouteHandlerBuilder MapLaravelRedirect(this IEndpointRouteBuilder endpoints,
        string uri, string destination, int status = 302)
    {
        ArgumentException.ThrowIfNullOrEmpty(destination);
        if (status is not (301 or 302 or 303 or 307 or 308))
            throw new ArgumentOutOfRangeException(nameof(status), "Use a redirect status of 301, 302, 303, 307, or 308.");

        var route = RouteUri.Parse(destination);
        var pattern = destination.Contains('{') ? RoutePatternFactory.Parse(route.Template) : null;
        var binder = pattern is null ? null : endpoints.ServiceProvider.GetRequiredService<TemplateBinderFactory>().Create(pattern);
        return endpoints.MapLaravelAny(uri, (HttpContext context) =>
        {
            var location = destination;
            if (pattern is not null)
            {
                var values = new RouteValueDictionary();
                foreach (var parameter in pattern.Parameters)
                {
                    if (context.Request.RouteValues.TryGetValue(parameter.Name, out var value))
                        values[parameter.Name] = value is IUrlRoutable model
                            ? model.GetRouteKey(route.BindingFields.GetValueOrDefault(parameter.Name)) : value;
                }
                var accepted = binder!.GetValues(null, values);
                location = accepted is null ? null : binder.BindValues(accepted.AcceptedValues);
                if (location is null) throw new InvalidOperationException($"Missing parameters for redirect to [{destination}].");
                if (!destination.StartsWith('/')) location = location.TrimStart('/');
            }
            context.Response.Headers.Location = location;
            var encoded = HtmlEncoder.Default.Encode(location);
            return Results.Content($"Redirecting to <a href=\"{encoded}\">{encoded}</a>.", "text/html", statusCode: status);
        });
    }
}
