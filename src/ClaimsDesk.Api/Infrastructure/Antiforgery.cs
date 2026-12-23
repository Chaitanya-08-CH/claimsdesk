using Microsoft.AspNetCore.Antiforgery;

namespace ClaimsDesk.Api.Infrastructure;

/// <summary>Refuses a change without the X-CSRF-TOKEN header. Applied to the whole API group.</summary>
public sealed class AntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public const string HeaderName = "X-CSRF-TOKEN";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var exempt = http.GetEndpoint()?.Metadata.GetMetadata<SkipAntiforgery>() is not null;
        if (!exempt && !await antiforgery.IsRequestValidAsync(http))
        {
            return Problems.Create(400, "invalid_csrf", "The page is out of date. Reload it and try again.");
        }

        return await next(context);
    }
}

/// <summary>Sign-in only: there is no session to protect yet, and the body must be JSON.</summary>
public sealed class SkipAntiforgery;
