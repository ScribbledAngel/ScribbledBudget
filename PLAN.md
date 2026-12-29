# ScribbledBudget: build plan

> Know what you have, know what you owe, and make your money work towards a life you actually enjoy.

NZD first, mobile first, local first. A friendly interface over honest arithmetic.

## What the app must answer

1. How much money do I have?
2. How much can I safely spend?
3. Am I on track this month?

## Architecture

| Piece | Choice | Why |
|---|---|---|
| App | .NET MAUI (Android first, Windows for development) | One C# codebase, native controls |
| Finance engine | `ScribbledBudget.Core`, plain .NET library | No UI or database dependencies, so every number can be unit tested |
| Storage | `ScribbledBudget.Data`, encrypted SQLite | Works offline; key held in the platform's secure storage |
| Charts | Drawn with MAUI Graphics | A few simple shapes, no extra dependency |
| Tests | xUnit | Engine, import and storage |

A server, cloud database and bank feeds are deliberately later. Phases 1 and 2 need none of them, and
not having a server is the strongest privacy position available.

```
src/ScribbledBudget.Core    models, calculations, import, insights
src/ScribbledBudget.Data    encrypted SQLite repository
src/ScribbledBudget.App     MAUI app
tests/ScribbledBudget.Tests
```

## Rules the engine must keep

- **Money is `decimal`**, stored as integer cents. Never floating point.
- **Not every deposit is income, not every withdrawal is an expense.** Each transaction has a kind:
  income, expense, internal transfer, or investment. Only income and expense affect the budget.
- **A transfer to a lender can be an expense.** Rules can mark a payment to a particular payee as a
  mortgage payment, and a withdrawal from that same place as a transfer rather than income.
- **Manual choices win.** Automatic rules never overwrite something the user classified by hand.
- **Imports are repeatable.** Importing the same file twice adds nothing, yet two genuinely identical
  purchases on one day are both kept.

### Available to spend

```
spendable = cash in spending and savings accounts
          - bills due before the next payday
          - money already set aside in goals
          - planned goal contributions still due before the next payday
```

Mortgage, loan and investment balances are not cash. Bills already paid are not subtracted twice.
A negative answer is shown as a shortfall, never hidden as zero. The app always shows the breakdown.

### On track

A budget compares average daily spend so far with what the remaining days allow, so the message is
"on track, about $22 a day left" and not just a percentage. Underspend in one category is offered as
flexibility elsewhere, never moved silently.

## Phases

### Phase 1: foundations
- [x] Accounts: everyday, savings, investment, mortgage/loan, property
- [x] CSV import with preview, NZ date formats and duplicate detection
- [x] Categorisation rules
- [x] Internal transfer detection
- [x] Monthly budgets with pace
- [x] Available to spend, with breakdown

### Phase 2: goals and property
- [x] Savings pots: target, date, priority, recommended weekly amount, estimated finish
- [x] Recurring bills
- [x] What-if calculator
- [x] Mortgage payoff projection
- [x] Property cash flow and maintenance sinking fund

### Phase 3: automation
- [x] Recurring transaction detection (on device)
- [x] Bill and weekly review reminders
- [x] Encrypted backup and restore
- [ ] Bank sync: **needs a decision** on an NZ open banking provider, an account with them, and a
      small server to hold provider credentials. Read-only access only.

### Phase 4: intelligence
- [x] Rule-based insights: unusual spending, category drift, price changes
- [x] Weekly review
- [x] Streaks, no-spend days, achievements
- [ ] Optional AI commentary: **needs a decision**, because it would send financial data off the device

## Security

- Database encrypted at rest; random key kept in platform secure storage.
- Biometric or device-credential lock.
- Bank passwords are never requested or stored.
- The app never moves money.
- No real financial data in this repository. It is public, so samples and tests use invented figures.

## Known limits

- "You haven't used this subscription" cannot be known from bank transactions. The app will list
  subscriptions with their yearly cost and ask, rather than claim to know.
- Projections assume steady contributions and are estimates, not financial advice.

## Added from real use

- [x] Account ownership: account numbers, the shared customer number behind suffixes, and your own name
      decide what is a transfer, even when only one side has been imported
- [x] Account numbers learned from matched transfers
- [x] Refunds reduce the spending they came from; expense claims are neither income nor spending
- [x] Payday plan: bills, spending, goals and the rest to savings, per pay
- [x] Month-by-month history with averages
- [x] Keyword list import
- [x] Property equity after selling costs
