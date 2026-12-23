# ClaimsDesk

An insurance claims app for a small team. Adjusters register claims and request payments, managers assign work and approve the larger payments, and every step stays in the claim's history.

It is built with C# on .NET 10, ASP.NET Core, PostgreSQL, React and TypeScript. The insurer, the people and the claims are all invented.

![A claim with its next step, payments and history](docs/claim.png)

## Try it

You need Docker with Compose, and `make`.

```sh
make demo
```

This builds the app, loads demo data and prints the address, three accounts and a random password. The app is open to your computer only.

| Account | Role | What to try |
|---|---|---|
| `dana@claimsdesk.example` | Adjuster, approves up to $1,000 | Register a claim, request a payment, settle a claim |
| `helen@claimsdesk.example` | Manager | Assign a claim, approve or reject a payment |
| `tom@claimsdesk.example` | Admin | Add a user or change a payment limit |

`make stop` stops it. `make reset` also deletes its data.

## The interesting parts

**Money rules hold when requests arrive together.** A payment request locks its claim, checks the coverage that is left and saves, all in one transaction. A test sends many requests at once and checks that the total never passes the limit. ([PaymentService.cs](src/ClaimsDesk.Api/Features/Payments/PaymentService.cs))

**Nobody approves their own payment.** The rule is in the domain code, and a database constraint backs it up.

**History can't be rewritten.** The web app connects with a database account that has no permission to change notes or events, or to delete claims and payments.

**Two people can't overwrite each other.** A change must name the version it was based on. An older version is refused, and the page offers to reload.

**A lost connection can't pay twice.** Every payment request carries a key, and sending it again returns the first payment.

**The frontend can't drift from the API.** TypeScript types are generated from the API description, and CI fails when either is out of date.

**Money is never a floating-point number.** It is `decimal` in C#, `numeric` in PostgreSQL and text in JSON.

## Screens

| Overview | Approvals |
|---|---|
| ![Open claims by age and status](docs/overview.png) | ![Payments waiting for a manager](docs/approvals.png) |

## Work on the code

You need the .NET 10 SDK, Node.js 24 and Docker.

```sh
make install
make api    # the API on port 5080, with a demo database
make web    # in a second terminal, the web app on port 5173
```

| Command | What it checks |
|---|---|
| `make lint` | Formatting and code rules |
| `make test` | Rules, the API against a real PostgreSQL, and the web app |
| `make e2e` | The main journeys and accessibility, in a browser. Run `npx playwright install chromium` in `tests/e2e` once before |
| `make openapi` | Updates the API description and the TypeScript types |

## Documents

[Product](PRD.md), [design](DESIGN.md), [architecture](ARCHITECTURE.md), [database](DATABASE.md), [API](API.md), [plan](IMPLEMENTATION_PLAN.md) and the [rules for coding agents](AGENTS.md).

## Limits

- The demo uses plain HTTP on your own computer. A hosted copy needs HTTPS, its own secrets, backups, and rate limits that know the visitor's address behind a proxy.
- Policies are read-only demo data. There are no file uploads, emails or real payments.
- The insurance rules are simplified and are not insurance advice.

## License

[MIT](LICENSE)
