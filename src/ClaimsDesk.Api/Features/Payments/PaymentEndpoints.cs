using System.Security.Claims;
using ClaimsDesk.Api.Features.Claims;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ClaimsDesk.Api.Features.Payments;

public static class PaymentEndpoints
{
    public static void MapPayments(this IEndpointRouteBuilder api)
    {
        api.MapPost("/claims/{id:guid}/payments", async (
            Guid id,
            RequestPaymentRequest request,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            ClaimsPrincipal principal,
            PaymentService service,
            CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParseExact(idempotencyKey, "D", out var key))
            {
                return Problems.Create(
                    400, "idempotency_key_required", "Send a UUID in an Idempotency-Key header.");
            }

            var result = await service.RequestAsync(
                id, key, request, CurrentUser.From(principal), cancellationToken);
            return result.Match<IResult>(
                sent => sent.Created
                    ? TypedResults.Created((string?)null, sent.Payment)
                    : TypedResults.Ok(sent.Payment),
                failure => failure.ToHttp());
        })
            .WithTags("Payments")
            .RequireAuthorization(Access.Adjuster)
            .Produces<PaymentView>()
            .Returns<PaymentView>(201, 400, 401, 403, 404, 409, 422);

        var payments = api.MapGroup("/payments").WithTags("Payments")
            .RequireAuthorization(Access.Manager);

        payments.MapGet("", async (
            string? status, int? page, int? pageSize, PaymentService service, CancellationToken cancellationToken) =>
            (await service.ListAsync(status, page, pageSize, cancellationToken))
                .Match(TypedResults.Ok, failure => failure.ToHttp()))
            .Returns<PagedResponse<ApprovalItem>>(200, 401, 403, 422);

        payments.MapPost("/{id:guid}/approve", async (
            Guid id, ClaimsPrincipal principal, PaymentService service, CancellationToken cancellationToken) =>
            (await service.ApproveAsync(id, CurrentUser.From(principal), cancellationToken))
                .Match(TypedResults.Ok, failure => failure.ToHttp()))
            .Returns<PaymentView>(200, 400, 401, 403, 404, 409);

        payments.MapPost("/{id:guid}/reject", async (
            Guid id, ReasonRequest request, ClaimsPrincipal principal, PaymentService service,
            CancellationToken cancellationToken) =>
            (await service.RejectAsync(id, request, CurrentUser.From(principal), cancellationToken))
                .Match(TypedResults.Ok, failure => failure.ToHttp()))
            .Returns<PaymentView>(200, 400, 401, 403, 404, 409, 422);
    }
}
