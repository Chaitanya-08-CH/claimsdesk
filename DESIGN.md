# ClaimsDesk: Design

Source of truth for visual design and UX. Product rules live in PRD.md.

## 1. Direction

A working tool for people who handle claims all day. It should feel like a clear ledger: dense enough to be useful, calm enough to read for hours.

Principles:

1. **The next step is obvious.** A claim page shows only the actions this person can take now.
2. **Numbers line up.** Money is right-aligned with tabular figures.
3. **History is part of the page,** not a hidden log.
4. **Explain a block.** If an action isn't possible, say why in one sentence.

## 2. Colour tokens

| Token | Value | Use |
|---|---|---|
| `bg` | #F4F6F5 | Page background |
| `surface` | #FFFFFF | Tables, panels |
| `text` | #18211E | Main text |
| `text-muted` | #55625D | Secondary text |
| `border` | #CBD3CF | Lines |
| `brand` | #14532D | Primary button, links, focus |
| `info` | #1D4E89 | New, InReview |
| `warn` | #8A4B00 | PendingApproval, ageing |
| `good` | #1E6B3A | Settled, Approved |
| `bad` | #9B1C1C | Denied, Rejected, errors |

Light theme only in the MVP. Text contrast is at least 4.5:1.

## 3. Typography

- System sans-serif stack for everything. Claim and policy numbers use the monospace stack.
- Sizes: 13, 14 (tables), 16 (body), 20, 26 px. Weights: 400, 500, 700.
- Line height: 1.5 for text, 1.35 for tables.

## 4. Spacing and layout

- Steps: 4, 8, 12, 16, 24, 32, 48 px. Corners: 6 px.
- Panels have a border and no shadow. Only dialogs have a shadow.
- Maximum content width: 1280 px.

## 5. Navigation

A top bar holds the product name, links for the role, the user name and Sign out. Managers see a count beside Approvals. The current page is marked by a line and `aria-current`.

## 6. Components

| Component | Rules |
|---|---|
| Button | Primary, secondary, danger, text. One primary per panel |
| Status badge | Text plus tinted background, from one shared mapping |
| Data table | Sticky header, sort control in the header, whole row is not a link; the claim number is |
| Filter bar | Filters live in the URL, so a view can be shared and the back button works |
| Money | One formatter: `$12,345.00` |
| Date | One formatter: `Dec 23, 2026`; exact time on history entries |
| Timeline | Newest first; who, what, when |
| Dialog | For assign, deny, reopen, approve and reject. Focus is trapped and then returned |
| Field | Label, optional help, input, error |
| Alert | Page-level error or success |

## 7. Forms

Validate when a field loses focus and again on submit. The server's answer is final and is shown beside the matching field. The payment form shows the remaining coverage and says "This needs manager approval" as soon as the amount passes the limit.

## 8. States

- **Loading:** placeholders in the shape of the content after 200 ms, so quick loads don't flicker.
- **Empty:** one sentence and, where useful, one action.
- **Error:** what failed and Try again. A lost session returns to sign-in and then back to the same page.

## 9. Interaction and motion

Motion is 150 ms or less, only for dialogs and colour changes, and off when reduced motion is set. Money actions wait for the server; nothing is shown as approved early.

## 10. Responsive behaviour

- 1024 px and wider: claim details on the left, actions and payments on the right.
- 640 to 1023 px: one column with actions first.
- Below 640 px: tables become labelled cards and navigation collapses to a menu.

## 11. Accessibility

WCAG 2.2 AA. Full keyboard use, visible focus, labels on every input, errors tied to fields, status never shown by colour alone, and live announcements for saved and failed actions.

## 12. Page guidance

| Page | Layout |
|---|---|
| Claims list | Filter bar, count, table: number, policyholder, type, status, owner, age |
| New claim | Two steps on one page: find the policy, then describe the loss |
| Claim detail | Header with number, status and actions; facts; payments; notes; timeline |
| Approvals | Table with claim, requester, amount, limit and age |
| Overview | Three figures, then open claims by status and the oldest ten claims |
| Users | Table and an edit dialog |
| Your account | Name, role and a form to change the password |
