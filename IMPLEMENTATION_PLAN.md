# ClaimsDesk: Implementation Plan

Each phase ends with a working, tested application.

## Phase 1: Foundation
- **Goal:** API, database and web app start together and CI is green.
- **Tasks:** 1.1 solution, web app, lint and formatting. 1.2 Docker Compose with PostgreSQL. 1.3 error format, health checks, security headers. 1.4 tokens, layout and core components. 1.5 CI with type generation.
- **Modules:** `Infrastructure/`, `web/src/components/`, `web/src/styles/`
- **Needs:** approved documents
- **Database/API:** first migration, health endpoints
- **Tests:** health, error format, one component
- **Done when:** a fresh clone starts with one command

## Phase 2: Sign-in and users
- **Goal:** identity and roles are in place.
- **Tasks:** 2.1 Identity, cookie, lockout. 2.2 antiforgery and deny-by-default policies. 2.3 sign-in page and protected routes. 2.4 user management.
- **Modules:** `Features/Auth`, `Features/Users`
- **Needs:** phase 1
- **Database/API:** users; `/auth/*`, `/users`
- **Tests:** lockout, deactivation, last admin, every endpoint has a policy
- **Done when:** each role sees only its own navigation and data

## Phase 3: Policies and claims
- **Goal:** claims can be registered, found and assigned.
- **Tasks:** 3.1 policies and demo seed. 3.2 register. 3.3 list with filters. 3.4 detail, notes and timeline. 3.5 assign, with edit conflicts.
- **Modules:** `Features/Policies`, `Features/Claims`
- **Needs:** phase 2
- **Database/API:** policyholders, policies, claims, claim_notes, claim_events
- **Tests:** date rules, filters, 412 and 428, permissions
- **Done when:** the register journey passes in a browser

## Phase 4: Status changes
- **Goal:** the claim lifecycle is enforced.
- **Tasks:** 4.1 status rules in the domain. 4.2 start, deny and reopen. 4.3 action panel that explains blocked actions.
- **Modules:** `Domain/`, `Features/Claims`
- **Needs:** phase 3
- **Database/API:** status endpoints except settle
- **Tests:** every pair of statuses, allowed and refused
- **Done when:** no refused change can be made through the API

## Phase 5: Payments and approvals
- **Goal:** money rules hold under pressure.
- **Tasks:** 5.1 request with limit, coverage and repeat protection. 5.2 approve and reject. 5.3 settle. 5.4 payment panel and Approvals page.
- **Modules:** `Features/Payments`
- **Needs:** phase 4
- **Database/API:** payments; payment endpoints, settle
- **Tests:** limit boundary, simultaneous requests, repeated key, self-approval
- **Done when:** the work, approve and finish journeys pass in a browser

## Phase 6: Overview
- **Goal:** managers see what needs attention.
- **Tasks:** 6.1 figures endpoint. 6.2 page.
- **Modules:** `Features/Overview`
- **Needs:** phase 5
- **Database/API:** `/overview`
- **Tests:** figures match known data
- **Done when:** figures agree with the filtered claims list

## Phase 7: Hardening and release
- **Goal:** ready for a stranger, and for the test automation project.
- **Tasks:** 7.1 security audit. 7.2 accessibility and small screens. 7.3 performance check with 10,000 claims. 7.4 versioned image, README, screenshots, license. 7.5 final audit.
- **Needs:** phase 6
- **Tests:** full suite on a fresh clone
- **Done when:** version 1.0.0 is published and the verdict is READY

## Recommended first task

**1.1:** create the solution and web app with linting, formatting and one passing test on each side.
