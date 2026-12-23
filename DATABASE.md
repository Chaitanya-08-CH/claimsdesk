# ClaimsDesk: Database

## 1. Technology

PostgreSQL 17 through EF Core 10. IDs are UUID version 7, created by the app. Times are `timestamptz` in UTC, cut to the microsecond before saving because PostgreSQL keeps no more. Money is `numeric(12,2)`.

## 2. ER diagram

```mermaid
erDiagram
  policyholders ||--o{ policies : holds
  policies ||--o{ claims : covers
  users |o--o{ claims : assigned
  users ||--o{ claims : registers
  claims ||--o{ claim_notes : has
  claims ||--o{ payments : has
  claims ||--o{ claim_events : records
  users ||--o{ claim_notes : writes
  users ||--o{ payments : requests
  users |o--o{ payments : decides
```

## 3. Tables

### users
ASP.NET Core Identity's user table with these additions. Identity also creates its own role and claim tables, unchanged.

| Column | Type | Rules |
|---|---|---|
| display_name | varchar(100) | required |
| payment_limit | numeric(12,2) | required, 0 or more, default 0 |
| is_active | boolean | default true |

Each user has exactly one role: Adjuster, Manager or Admin.

### policyholders
| Column | Type | Rules |
|---|---|---|
| id | uuid | PK |
| full_name | varchar(150) | required |
| email | varchar(254) | required |
| phone | varchar(30) | nullable |

### policies
| Column | Type | Rules |
|---|---|---|
| id | uuid | PK |
| policy_number | varchar(20) | unique |
| policyholder_id | uuid | FK policyholders |
| type | varchar(20) | `Auto` or `Property` |
| starts_on, ends_on | date | end after start |
| coverage_limit | numeric(12,2) | above 0 |

### claims
| Column | Type | Rules |
|---|---|---|
| id | uuid | PK |
| claim_number | varchar(20) | unique, built from a database sequence |
| policy_id | uuid | FK policies |
| type | varchar(20) | must equal the policy type |
| loss_date | date | inside the policy period |
| description | varchar(2000) | 10 or more characters |
| status | varchar(20) | `New`, `InReview`, `Settled` or `Denied` |
| assigned_to | uuid | FK users, nullable |
| denial_reason | varchar(500) | required when Denied, otherwise null |
| registered_by | uuid | FK users |
| registered_at | timestamptz | required |
| finished_at | timestamptz | set only when Settled or Denied |

The `xmin` system column is the row version. Gaps in claim numbers are acceptable.

### claim_notes
| Column | Type | Rules |
|---|---|---|
| id | uuid | PK |
| claim_id | uuid | FK claims |
| author_id | uuid | FK users |
| body | varchar(4000) | required |
| created_at | timestamptz | required |

### payments
| Column | Type | Rules |
|---|---|---|
| id | uuid | PK |
| claim_id | uuid | FK claims |
| payee | varchar(150) | required |
| amount | numeric(12,2) | above 0 |
| reason | varchar(500) | required |
| status | varchar(20) | `PendingApproval`, `Approved` or `Rejected` |
| requested_by, requested_at | uuid, timestamptz | FK users |
| decided_by | uuid | FK users, null when pending or approved automatically |
| decided_at | timestamptz | null only when pending |
| rejection_reason | varchar(500) | required when Rejected, otherwise null |
| idempotency_key | uuid | unique with requested_by |

Check: `decided_by` differs from `requested_by`.

### claim_events
| Column | Type | Rules |
|---|---|---|
| id | bigint identity | PK, gives the order |
| claim_id | uuid | FK claims |
| actor_id | uuid | FK users |
| type | varchar(40) | for example `StatusChanged`, `PaymentApproved` |
| data | jsonb | IDs, old and new values, and the reason for a denial or reopening |
| created_at | timestamptz | required |

### ended_sessions
| Column | Type | Rules |
|---|---|---|
| id | uuid | PK, the session that was signed out |
| expires_at | timestamptz | 8 hours after sign-out, when no cookie can still be valid |

Checked on every request, so a copied cookie stops working at sign-out. Old rows go at the next sign-out.

## 4. Indexes

| Index | Query it serves |
|---|---|
| claims (status, registered_at) | List filter and ageing |
| claims (assigned_to, status) | An adjuster's own claims |
| claims (policy_id) | Foreign key |
| payments (claim_id) | Claim page and coverage check |
| payments (requested_at) where status is PendingApproval | Approvals page |
| claim_events (claim_id, id) | Timeline |
| claim_notes (claim_id, created_at) | Notes |
| policies (policyholder_id) | Foreign key |
| user_roles (user_id), unique | One role per user |

Name search matches the start of any word in a name, which an ordinary index can't serve. With 10,000 claims it stays far below the time limit, so there is no index for it.

## 5. Rules checked in the service

Loss date inside the policy period, type matching the policy, coverage total, status changes and ownership. The coverage check runs while the claim row is locked.

## 6. Ownership and row-level security

The app connects as one database user, and every staff member may read all claims, so row-level security would add little. Write ownership is enforced in services and tested. The app account cannot update or delete `claim_events` or `claim_notes`, delete claims or payments, change policies, or change the schema.

## 7. Sensitive data

Names, emails, phones and claim text are personal data. The repository uses synthetic data only. Passwords are hashed by Identity. Personal fields stay out of logs. `claim_events.data` holds no names or payees; they are looked up when read.

## 8. Migrations and seed data

- EF Core migrations, reviewed as SQL before merging. A merged migration is never edited.
- The `migrate` command applies them with the owner account, sets the permissions of the app account, and loads the demo data if asked. The web app itself never migrates.
- Demo seed: 3 adjusters, 1 manager, 1 admin, 50 policyholders, 60 policies and 80 claims across all statuses, from a fixed random seed.
- A separate command creates 10,000 claims for the performance check.

## 9. Backup and recovery

For a hosted copy: daily `pg_dump`, 7 days kept, and one restore test before launch. The local demo can be rebuilt from the seed.

```sh
docker compose exec -T db pg_dump -U claimsdesk_owner -Fc claimsdesk > claimsdesk.dump
docker compose exec -T db createdb -U claimsdesk_owner restored
docker compose exec -T db pg_restore -U claimsdesk_owner -d restored --exit-on-error < claimsdesk.dump
```
