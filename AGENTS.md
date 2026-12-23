# Rules for the coding agent: ClaimsDesk

Read PRD.md, DESIGN.md, ARCHITECTURE.md, DATABASE.md and API.md before the first change. If they conflict with a request or each other, stop and ask.

## Before changing code
- Inspect the feature folder, its tests and shared components first. Reuse what exists.
- Work on one task from IMPLEMENTATION_PLAN.md at a time.
- Keep the change small. No unrelated edits.

## Product rules that must never break
- Nobody approves their own payment.
- Approved plus pending payments never exceed coverage, even with simultaneous requests.
- Notes and claim events are never edited or deleted.
- Money is `decimal` in C# and a string in JSON. Never `double`, and never JavaScript arithmetic on money.

## C#
- Nullable reference types on, warnings are errors.
- Domain code has no EF Core or ASP.NET references.
- Endpoints stay thin; services return typed results for expected failures. Exceptions are for the unexpected.
- Pass cancellation tokens. No blocking on async code.
- Use the injected clock, not `DateTime.Now`.

## TypeScript and React
- Strict mode. No `any`, no unchecked casts on server data.
- API types are generated. Never write them by hand or edit the generated file.
- Server data lives in TanStack Query, filters in the URL, and the rest in local state.
- Use shared components, tokens and the money and date formatters.
- Handle loading, empty, error and success for every query.

## Security
- Every endpoint names a policy and gets allow and deny tests.
- Ownership is checked in the service. Hiding a button is not security.
- Secrets come from the environment. Never log passwords, cookies, notes or payee names.
- No raw SQL built from input. No `dangerouslySetInnerHTML`.

## Database
- A schema change needs a migration and a DATABASE.md update in the same commit.
- Never edit a merged migration.

## Tests
- API tests use real PostgreSQL, not an in-memory substitute.
- A bug fix starts with a failing test.
- Never skip or loosen a test to get green.
- Before saying a task is done, run build, lint and affected tests, and report the real output.

## Dependencies
- Use the framework first. A new package needs a reason in the pull request.

## Documentation and Git
- Update the matching document when behaviour changes. An API change updates API.md and the generated types.
- One task per branch, small commits, clear messages.
- Never force-push `main`.
