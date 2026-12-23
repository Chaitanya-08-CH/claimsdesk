namespace ClaimsDesk.Api.Infrastructure;

public static class UnmatchedRoutes
{
    /// <summary>
    /// Answers 404, 405 and 415 before authorization runs. Otherwise the deny-by-default policy
    /// would turn a mistyped address into a misleading 401 or 403.
    /// </summary>
    public static IApplicationBuilder UseUnmatchedRoutes(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            switch (context.GetEndpoint())
            {
                case RouteEndpoint:
                    return next(context);
                case { RequestDelegate: { } respond }:
                    return respond(context); // The router's own 405 or 415 answer.
                default:
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
            }
        });
}
