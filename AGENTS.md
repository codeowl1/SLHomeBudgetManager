# Agent and contributor notes

New features and bug fixes need regression coverage in the existing hand-written `--verify-*` checks. Do not add a third-party test framework.

Run every verifier:

```bash
dotnet build src/SLHomeBudgetManager/SLHomeBudgetManager.csproj
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-all
```

`--verify-all` runs the catalog in `VerifierCatalog`, prints a pass/fail summary, and exits non-zero if any verifier fails or a required verifier is missing from the catalog. Individual checks such as `--verify-crud` still work.

Keep tests deterministic, offline, and isolated from real user data. Use temporary files, sample budgets, and the in-memory Drive transport.

Pull requests are gated by the GitHub Actions check named `tests`.
