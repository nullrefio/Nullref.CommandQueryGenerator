# Nullref.CommandQueryGenerator

## Publishing

`.\publish.ps1` tests, packs and pushes to https://nuget.nullref.io/index.json (`-PackOnly` stops before the push).
The feed belongs to `Nullref.Common`: the script reads its `nuget-feed` folder, expected next to this repository.
A published version can be downloaded by anyone, so check what is packed first.

## Log

**2026-12-27**
- Chris asked to publish this library to the public feed like the other Nullref libraries.
- Claude added the MIT license (as on the other libraries), GitHub project/repository URLs, a description and `publish.ps1`.
- Published 2026.1227.2017, the first version on the public feed. Restored and run from the feed in a sample project.
- Chris asked to bring over newer code from the earlier copy of this library, under Nullref names only.
  Added `Nullref.Analyzers.DesignRules` and its tests, and the newer generator fixes. 96 tests pass.
- Claude's choices: rule IDs use `NR` (`NR0001`, `NRCQ0001`); `ServiceBase` and `ISettings` are accepted
  under any `Nullref.` namespace; one test for a second namespace root was dropped; CI files were not copied.
- Chris asked for a README, the Nullref.Common license (already identical), plan removal (none in this repo) and publishing.
- Published `CommandQueryGenerator` and `DesignRules` 2026.1227.2027. `publish.ps1` now publishes both.
- Found while testing the README: void commands fail to compile with MediatR 12+; validatable parameters need a
  consumer-side parameterless `Validate()` extension. Both are documented, neither is fixed.
- `docs/design-rules.md` is a copy of the rule titles; update it when rules change.

**2026-12-28**
- Chris asked to squash the Git history into one commit and rewrite it. Commit IDs from before this no longer
  exist, including the source commit recorded in the 2026.1227.2017 and 2026.1227.2027 packages.

## Known limits

- Consumers need the MediatR package, and `ImplicitUsings` or their own `using` lines for `List<>`, `Task<>` and `Guid`:
  generated code does not import them all.
- The package depends on `Microsoft.CodeAnalysis.CSharp`, so consumers restore Roslyn too.
- The method name keeps its `Async` suffix in generated class names (`GetIdsAsyncWidgetQuery`).
