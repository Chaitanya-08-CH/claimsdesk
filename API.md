# ClaimsDesk: API

## 1. Conventions

- Base path `/api/v1`, JSON, camelCase names. Status values are text.
- Dates are `YYYY-MM-DD`; times are ISO 8601 in UTC. Money is a string with two decimals, such as `"1250.00"`, so JavaScript never rounds it.
- OpenAPI is served at `/openapi/v1.json` in development and saved in `openapi/v1.json`. CI fails if the saved copy is out of date.

## 2. Authentication

Sign-in sets a cookie. Every POST, PUT and PATCH except sign-in needs the `X-CSRF-TOKEN` header, whose value comes from `GET /auth/csrf`. Sign-in is protected by the JSON content type and the strict same-site cookie.

## 3. Endpoints

| Method and path | Purpose | Roles |
|---|---|---|
| POST `/auth/login` | Sign in | Public |
| POST `/auth/logout` | Sign out | All |
| GET `/auth/me` | Current user, role and limit | All |
| GET `/auth/csrf` | Antiforgery token | All |
| POST `/auth/password` | Change own password, which signs out other devices | All |
| GET `/policies?search=` | Find policies, up to 20 | Adjuster, Manager |
| GET `/claims` | List with filters | Adjuster, Manager |
| POST `/claims` | Register | Adjuster, Manager |
| GET `/claims/{id}` | Detail with payments and remaining coverage | Adjuster, Manager |
| GET `/claims/{id}/events` | Timeline | Adjuster, Manager |
| GET, POST `/claims/{id}/notes` | Read, add notes | Adjuster, Manager |
| PUT `/claims/{id}/assignee` | Assign | Manager |
| POST `/claims/{id}/start` | New to InReview | Assigned adjuster |
| POST `/claims/{id}/settle` | InReview to Settled | Assigned adjuster |
| POST `/claims/{id}/deny` | InReview to Denied | Assigned adjuster |
| POST `/claims/{id}/reopen` | Back to InReview | Manager |
| POST `/claims/{id}/payments` | Request a payment | Assigned adjuster |
| GET `/payments?status=PendingApproval` | Approval list | Manager |
| POST `/payments/{id}/approve` | Approve | Manager, not the requester |
| POST `/payments/{id}/reject` | Reject | Manager, not the requester |
| GET `/overview` | Manager figures | Manager |
| GET `/adjusters` | Active adjusters for assigning | Manager |
| GET, POST `/users` | List, create | Admin |
| PATCH `/users/{id}` | Name, role, limit, active state, new password | Admin |

Outside the base path: GET `/health/live` and GET `/health/ready`, public and without details.

## 4. Main request bodies

| Endpoint | Body |
|---|---|
| POST `/claims` | `policyId`, `lossDate`, `description` (type comes from the policy) |
| PUT assignee | `userId` |
| deny, reopen, reject | `reason`, 10 to 500 characters |
| POST payments | `payee`, `amount`, `reason` |
| POST `/users` | `email`, `displayName`, `role`, `paymentLimit`, `password` |
| PATCH `/users/{id}` | Any of `displayName`, `role`, `paymentLimit`, `isActive`, `password` |
| POST `/auth/password` | `currentPassword`, `newPassword` (12 to 128 characters) |

## 5. Edit conflicts and repeats

- `GET /claims/{id}` returns an `ETag`. Assign, start, settle, deny and reopen need it back in `If-Match`. A missing header returns 428; an old one returns 412.
- A payment request needs an `Idempotency-Key` header with a UUID. Repeating the same key and body returns the first payment with status 200. The same key with a different body returns 409.
- Approving or rejecting a payment that is already decided returns 409.

## 6. Status codes

| Status | When |
|---|---|
| 200, 201, 204 | Success, created, no content |
| 400 | Malformed request or missing antiforgery token |
| 401 | Not signed in |
| 403 | Role or ownership does not allow it |
| 404 | Not found |
| 409 | A business rule refuses it, with a code |
| 412, 428 | Edit conflict, missing `If-Match` |
| 405, 413, 415 | Wrong method, body too large, body is not JSON |
| 422 | Field validation |
| 429 | Too many requests |
| 500 | Unexpected, with a trace ID |
| 503 | The database is down |

## 7. Error format

Problem Details with `type`, `title`, `status`, `code` and `traceId`. Validation errors add `errors`, keyed by field.

Rule codes: `invalid_transition`, `claim_unassigned`, `assignee_not_adjuster`, `coverage_exceeded`, `payment_pending`, `payment_required`, `payments_exist`, `already_decided`, `self_approval`, `idempotency_mismatch`, `last_admin`.

`self_approval` is returned with status 403. The others use 409.

Other codes: `validation_failed`, `bad_request`, `invalid_csrf`, `idempotency_key_required`, `sign_in_failed`, `not_signed_in`, `forbidden`, `not_found`, `method_not_allowed`, `edit_conflict`, `if_match_required`, `too_large`, `unsupported_media_type`, `too_many_requests`, `unavailable`, `unexpected`.

`GET /claims/{id}` lists the caller's `actions`. An action is `null` when it does not fit the person or the status. Otherwise it says whether it is available and, if not, why.

## 8. Lists

`page` starts at 1. `pageSize` defaults to 25 with a maximum of 100. The response holds `items`, `page`, `pageSize` and `total`.

`GET /claims` accepts `status`, `type`, `assignedTo` (a user ID, `me` or `none`), `search` (claim number or policyholder) and `sort` (`registeredAt` or `-registeredAt`). An unknown filter value returns 422.

## 9. Rate limits

Sign-in: 10 per minute per address, plus account lockout. Everything else: 300 per minute per user.

## 10. Integrations

No external APIs or webhooks. Settings are in ARCHITECTURE.md section 9.

## 11. Privacy and failures

Responses contain only fields a screen needs. Policy search returns the name and policy number, not contact details. If the database is down, the API returns 503 and the readiness check fails.
