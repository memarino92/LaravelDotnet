using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace LaravelDotnet.Routing;

public static class RouteConstraintExtensions
{
    public static T WhereAlpha<T>(this T route, params string[] names) where T : IEndpointConventionBuilder =>
        Apply(route, "[a-zA-Z]+", names);
    public static T WhereAlphaNumeric<T>(this T route, params string[] names) where T : IEndpointConventionBuilder =>
        Apply(route, "[a-zA-Z0-9]+", names);
    public static T WhereNumber<T>(this T route, params string[] names) where T : IEndpointConventionBuilder =>
        Apply(route, "[0-9]+", names);
    public static T WhereUuid<T>(this T route, params string[] names) where T : IEndpointConventionBuilder =>
        Apply(route, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", names);
    public static T WhereUlid<T>(this T route, params string[] names) where T : IEndpointConventionBuilder =>
        Apply(route, "[0-7][0-9a-hjkmnp-tv-zA-HJKMNP-TV-Z]{25}", names);
    public static T WhereIn<T>(this T route, string name, params string[] alternatives) where T : IEndpointConventionBuilder =>
        Apply(route, string.Join('|', alternatives), [name]);
    public static T Where<T>(this T route, string name, string expression) where T : IEndpointConventionBuilder =>
        Apply(route, expression, [name]);

    private static T Apply<T>(T route, string expression, string[] names) where T : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(expression);
        var parameters = names.ToArray();
        foreach (var name in parameters) ArgumentException.ThrowIfNullOrEmpty(name);
        var constraint = new WhereConstraint(new Regex($@"\A(?:{expression})\z", RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(250)));
        route.Add(endpoint =>
        {
            if (endpoint is not RouteEndpointBuilder builder) return;
            var original = builder.RoutePattern;
            var policies = new RouteValueDictionary();
            // Inline policies are restored by parsing the route text. Preserve additional policy instances.
            foreach (var (name, references) in original.ParameterPolicies)
            {
                policies[name] = references.Select(p => p.ParameterPolicy).OfType<IParameterPolicy>()
                    .Where(p => p is not WhereConstraint || !parameters.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
            }
            foreach (var name in parameters)
            {
                if (original.GetParameter(name) is null) continue;
                if (!policies.TryGetValue(name, out var current)) policies[name] = current = new List<IParameterPolicy>();
                ((List<IParameterPolicy>)current!).Add(constraint);
            }
            builder.RoutePattern = RoutePatternFactory.Parse(original.RawText!, new RouteValueDictionary(original.Defaults),
                policies, new RouteValueDictionary(original.RequiredValues));
        });
        return route;
    }

    private sealed class WhereConstraint(Regex regex) : IRouteConstraint
    {
        public bool Match(HttpContext? httpContext, IRouter? route, string routeKey, RouteValueDictionary values,
            RouteDirection routeDirection)
        {
            if (routeDirection == RouteDirection.UrlGeneration) return true;
            var value = Convert.ToString(values[routeKey], CultureInfo.InvariantCulture);
            if (value is null) return false;
            try { return regex.IsMatch(value); }
            catch (RegexMatchTimeoutException) { return false; }
        }
    }
}
