# ClaimsDesk: Product Requirements

Status: draft for approval. This file is the source of truth for the coding agent.

## 1. Problem

In a small insurance team, a claim moves between email, spreadsheets and a policy system. Nobody can see who owns it, payments go out without a second look, and it is hard to explain later why a claim was paid or denied.

## 2. Value proposition

ClaimsDesk gives each claim one owner, one status and one history. The system, not a policy document, enforces who may approve a payment and how much.

## 3. Target users

| User | Need |
|---|---|
| Adjuster | A clear list of own claims and what to do next |
| Manager | Assign work, approve larger payments, spot ageing claims |
| Admin | Manage staff accounts and payment limits |

## 4. Core journeys

1. **Register.** An adjuster finds a policy, records the loss, and the claim gets a number.
2. **Work.** A manager assigns the claim. The adjuster starts the review, adds notes and requests a payment.
3. **Approve.** A payment within the adjuster's limit is approved at once. A larger one waits for a manager.
4. **Finish.** The adjuster settles or denies the claim. A manager can reopen it.

## 5. User stories

- US1: As an adjuster, I can find a policy by number or policyholder name and register a claim.
- US2: As an adjuster, I can filter the claims list by status, owner and type.
- US3: As a manager, I can assign or reassign a claim.
- US4: As an adjuster, I can add notes that nobody can edit later.
- US5: As an adjuster, I can request a payment and see whether it needs approval before I send it.
- US6: As a manager, I can approve or reject a payment with a reason.
- US7: As a manager, I can see open claims by status and age.
- US8: As any user, I can read the full history of a claim.
- US9: As an admin, I can create users, set roles and limits, and deactivate accounts.

## 6. Functional requirements

### Claims
- FR1: A claim needs a policy, type (auto or property), loss date and description. The loss date must be inside the policy period and not in the future.
- FR2: Claim numbers look like `CLM-2026-000123` and are never reused.
- FR3: Only these status changes are allowed:

| From | To | Who | Condition |
|---|---|---|---|
| New | InReview | Assigned adjuster | Claim has an owner |
| InReview | Settled | Assigned adjuster | At least one approved payment, none pending |
| InReview | Denied | Assigned adjuster | Reason given, no pending or approved payments |
| Settled, Denied | InReview | Manager | Reason given |

- FR4: If two people edit the same claim, the second save is refused with a clear message. Nothing is silently overwritten.

### Payments
- FR5: A payment has a payee, an amount above zero with two decimals, and a reason. It can be requested only while the claim is InReview, by its assigned adjuster.
- FR6: If the amount is at or below the adjuster's limit, the payment is approved automatically. Otherwise it is PendingApproval.
- FR7: Approved plus pending payments on a claim can never exceed the policy's coverage limit.
- FR8: A manager approves or rejects a pending payment. Nobody can approve their own request. Rejecting needs a reason.
- FR9: Sending the same request twice creates one payment.

### History and overview
- FR10: Every status change, assignment, note and payment event is recorded with who and when, and cannot be edited.
- FR11: The manager overview shows open claims by status, open claims older than 30 days, and payments waiting for approval.

### Users
- FR12: An admin can create, edit and deactivate users. A deactivated user is signed out on the next request.
- FR13: The last active admin cannot be deactivated or change role.
- FR14: Anyone can change their own password, which signs out their other devices.
- FR15: An admin can set a new password for someone who forgot theirs.
- FR16: A warning appears 5 minutes before an idle session ends.

## 7. Non-functional requirements

- NFR1: 95% of list requests finish in under 300 ms with 10,000 claims on a laptop.
- NFR2: Money is stored as exact decimals, in US dollars only.
- NFR3: Starts with one Docker command.
- NFR4: Meets WCAG 2.2 AA.
- NFR5: Works from 360 px wide screens up.

## 8. Screens

Sign in; Claims list; New claim; Claim detail; Approvals; Overview; Users; Your account.

## 9. Roles and permissions

| Action | Adjuster | Manager | Admin |
|---|---|---|---|
| View claims and history | Yes | Yes | No |
| Register claims, add notes | Yes | Yes | No |
| Start, settle, deny | Own claims | No | No |
| Request payments | Own claims | No | No |
| Assign, reopen | No | Yes | No |
| Approve or reject payments | No | Yes | No |
| Overview | No | Yes | No |
| Manage users | No | No | Yes |

## 10. Data requirements

Users, policyholders, policies, claims, notes, payments and claim events. Policies and policyholders are seeded and read-only. All data is synthetic.

## 11. Integrations

None in the MVP. An approved payment is a record; no money moves.

## 12. Loading, empty and error states

| Screen | Loading | Empty | Error |
|---|---|---|---|
| Claims list | Placeholder rows | "No claims match these filters" and Clear filters | Message with Try again |
| Claim detail | Placeholder sections | "No notes yet", "No payments yet" | Not found page, or Try again |
| Approvals | Placeholder rows | "No payments are waiting" | Message with Try again |
| Any form | Button shows progress, no double submit | Not applicable | Messages beside fields, input kept |
| Edit conflict | Not applicable | Not applicable | "Someone changed this claim. Reload to see the latest version." |

## 13. MVP scope

Sections 6 to 12, seeded demo data, automated tests, Docker setup and generated API documentation.

## 14. Out of scope

Customer portal, file uploads, email, real payments, fraud scoring, reserves, several currencies, several companies, single sign-on.

## 15. Success criteria

- All four journeys pass in automated browser tests.
- Every permission in section 9 has an allow test and a deny test at API level.
- Simultaneous requests cannot push a claim over its coverage limit, proven by a test.
- A new user can clone, start and settle a claim in under 5 minutes.

## 16. Assumptions

- A1: One company and one team.
- A2: Claims are for a fictional insurer. The rules are simplified and are not insurance advice.
- A3: Managers do not work claims themselves, which keeps approval separate from requesting.

## 17. Decisions

The recommended options were approved on 2026-12-23. FR14 to FR16 were added while building.

| # | Decision | Recommended |
|---|---|---|
| D1 | Insurance claims as the subject? | Yes, it has real rules and fits Des Moines employers |
| D2 | PostgreSQL or SQL Server? | PostgreSQL, because it runs natively on Apple silicon |
| D3 | File uploads in the MVP? | No, add them after release |
| D4 | License | MIT |
| D5 | Public hosted demo? | Decide after phase 7 |
