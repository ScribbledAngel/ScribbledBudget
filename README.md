# ScribbledBudget

A friendly, local-first budgeting app for New Zealand, built with .NET MAUI. It answers three questions:
how much money do I have, how much can I spend, and am I on track?

Everything is encrypted on the device. There is no server, no account and no bank password.
See [PLAN.md](PLAN.md) for the design, the rules behind the numbers, and what's next.

## Run it

Needs the .NET 11 SDK with the `android` and `maui-windows` workloads.

```powershell
dotnet test tests/ScribbledBudget.Tests
```

On an Android phone with USB debugging on:

```powershell
dotnet build src/ScribbledBudget.App -f net11.0-android -p:RuntimeIdentifier=android-arm64 -t:Run
```

Choose **Look around with sample data** on first launch to explore an invented household.

Never commit real statements or backups: this repository is public.
