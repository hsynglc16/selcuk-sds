# Sub-project 2 — Execution handoff (2026-12-08)

Execution mode: superpowers:subagent-driven-development (one implementer agent per task, then spec + quality review, fixes re-reviewed).

Plans:
- `docs/superpowers/plans/2026-12-08-subproject-2a-backend-bologna-import.md` (2A)
- `docs/superpowers/plans/2026-12-08-subproject-2b-frontend-bologna-import.md` (2B)

Spec: `docs/superpowers/specs/2026-12-08-subproject-2-bologna-import-design.md` (decision K6 = skip failed details).

No git repo. Baseline snapshot of the code before 2A (to diff during reviews), taken at session start:
`C:/Users/hsyng/AppData/Local/Temp/claude/s/855597932441/scratchpad/baseline` (backend/, backend.tests/, frontend/src). It may be wiped by temp cleanup.

## Status

The backend builds with 0 errors. `dotnet test backend.tests/SelcukSDS.Tests.csproj` passes 265/265.

**2A tasks done and approved:**

| Task | Content |
|---|---|
| 1, 2 | Entities, EF configuration |
| 3 | Parser |
| 4 | Diff |
| 5 | Client; old service removed |
| 6 | Contracts, error codes, permission |
| 7 | OutcomeSetService |
| 9 | ScoringService |

Task 9 was run before Tasks 3 and 4 so that the test project compiles.

**Remaining:**
- 2A: Task 8 (BolognaImportService), Task 10 (controllers), Task 11 (migration on Postgres), Task 12 (live smoke test).
- 2B: all 12 tasks.

## Changes beyond the plan text, decided in review

**Already implemented:**
- `BolognaConfigurations.cs` has extra FKs:
  - `LearningOutcomeSet.ImportBatchId` → batch (SetNull).
  - `CreatedById` → User (SetNull).
  - `Batch.StartedById` → User (Restrict).
  - `AppliedById` → User (SetNull).
  - `Item.MatchedCourseId` → Course (SetNull).
- The filtered-index statuses are built with `nameof`.
- `BolognaClient` catches `OperationCanceledException`, not only `TaskCanceledException`, as a timeout.
- `Program.cs`:
  - `IBolognaClient` and `IOutcomeSetService` are registered.
  - A TODO marks where `IBolognaImportService` goes (Task 8).
- `BolognaHtmlParser`:
  - Every regex has a 2 s match timeout.
  - The hours are read only after the "Teorik Saati / Uygulama" label; without the label they are null.
  - Extra broken-HTML tests.
- `BolognaDiff`:
  - Catalog codes that normalize to the same value are "ambiguous": the listed row gets blocked with a warning, and the catalog course is not reported as Removed.
  - Null incoming hours mean "unknown" and never count as a change.
- `ScoringService.CompleteExamAsync`:
  - The legacy-format check runs first.
  - Null mapping entries and duplicate `LearningOutcomeId` values are rejected with a 400.
  - Allowed ids are held in a HashSet.
- `OutcomeSetService.UpgradeOfferingAsync` itself returns 409 TERM_LOCKED for a non-Active term, before touching any mapping. Tests cover this and the NotFound case.

**To apply in the remaining tasks:**
- **Task 8:**
  - `CopyFields` must not overwrite the catalog hours with null when the incoming hours are null (unknown).
  - `DecideAsync` must reject `Decision = Pending`.
  - Register `AddScoped<IBolognaImportService, BolognaImportService>()` and remove the TODO.
  - Include `SkipFailedAsync` and its test (already in the plan text).
  - Set `ConcurrencyStamp = Guid.NewGuid()` on every status change.
- **Tasks 8 and 10:**
  - A concurrent `CreateSetAsync` may hit the unique (CourseId, VersionNo) index. Catch `DbUpdateException` and return 409 instead of 500.
  - Map `BOLOGNA_PARSE_FAILED` and `BOLOGNA_UNAVAILABLE` to `ServiceErrorType.Upstream` (502). Map `BOLOGNA_PROGRAM_MISSING` to Validation (400).
- **Task 10:** controllers must pass `TermStatus` in `AccessTarget`, so that an authorized user on a non-Active term gets 409 and an assistant gets 403.

## Known minor items left open
- `CatalogCoursesController.NormalizeCode` keeps '-' while `BolognaDiff.NormalizeCode` strips it. There is no crash any more, but "BIL-301" and "BIL301" in the same department both end up blocked.
- When the Bologna list has an empty Semester or ECTS and the catalog has a value, the course is still classified Changed.

## Notes
- `ScopeAuthorizationFilterTests` generates cases from controller endpoints. Removing or adding endpoints changes the test count; that is expected.
- Review prompts compared the code with the baseline snapshot using `diff -u --strip-trailing-cr`. The files use CRLF line endings and no BOM.

## Final status (2026-12-08, later)

Sub-project 2 is complete and uncommitted on `main`:
- 2A: Tasks 1-12 are done, reviewed and approved.
- 2B: Tasks 1-12 are done, reviewed and approved.

Verification:
- Backend: `dotnet test` passes 330/330.
- Frontend: `npm run build` succeeds, and `npx vitest run` passes 169/169 in three consecutive runs.
- A live Playwright tour against bologna.selcuk.edu.tr passed: import, apply, manual version, upgrade banner, assistant gets 403, wizard step 5.

The live tour left demo data in the dev DB:
- 3 BM courses (3301151, 3301152, 3301156) with v1 Bologna outcome sets, plus v2 Manual for 3301151.
- Offering id 3 in 2026-2027 Güz, on v2.
- Exam id 2 with 5 synthetic students.
- Bologna batches: #6 Applied, #5 Discarded.

Follow-ups, not done:
- The shared Modal has no Escape handling and no focus trap.
- The analysis page shows "%0" for outcomes with no mapped questions; "—" would be clearer.
- `CatalogCoursesController.NormalizeCode` keeps '-', while `BolognaDiff` strips it.
- Detail-fetch failures are not logged.
- The 0-outcome warning wording is misleading for New rows.
