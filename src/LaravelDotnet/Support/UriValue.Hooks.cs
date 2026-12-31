using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Support;

public partial class UriValue : IResult
{
    public UriValue Dump(params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        VarDumper.Dump(Value(), arguments.Length == 0 ? null : "1");
        for (var index = 0; index < arguments.Length; index++) VarDumper.Dump(arguments[index], (index + 2).ToString(CultureInfo.InvariantCulture));
        return this;
    }
    public Http.UriRedirectResponse ToResponse(HttpContext? request = null) => new(Value());
    public Task ExecuteAsync(HttpContext httpContext) => ToResponse(httpContext).ExecuteAsync(httpContext);
}
