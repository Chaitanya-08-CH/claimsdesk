namespace ClaimsDesk.Api.Infrastructure;

/// <summary>Describes an endpoint's responses for the OpenAPI document.</summary>
public static class EndpointDocs
{
    public static RouteHandlerBuilder Returns<T>(this RouteHandlerBuilder endpoint, int success, params int[] problems) =>
        endpoint.Produces<T>(success).WithProblems(problems);

    public static RouteHandlerBuilder Returns(this RouteHandlerBuilder endpoint, int success, params int[] problems) =>
        endpoint.Produces(success).WithProblems(problems);

    private static RouteHandlerBuilder WithProblems(this RouteHandlerBuilder endpoint, int[] statuses)
    {
        foreach (var status in statuses)
        {
            endpoint.Produces<ApiProblem>(status, "application/problem+json");
        }

        return endpoint;
    }
}

/// <summary>The shape of every error. Used only to describe it; responses are built in Problems.</summary>
public sealed record ApiProblem(string Type, string Title, int Status, string Code, string TraceId)
{
    /// <summary>Messages by field name. Present only with status 422.</summary>
    public Dictionary<string, string[]>? Errors { get; init; }
}
