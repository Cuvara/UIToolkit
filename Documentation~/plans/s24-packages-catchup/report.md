PASS pending PR CI: uitoolkit integration QA PASS; plan-wide gate NOT_READY only on netcode and unitydots tasks (none in uitoolkit), PR opened by the run lead

# Run report - s24-packages-catchup / uitoolkit (integration)

Candidate SHA: 11c88706e9bd6de4e4a69c30bc24ebfefa829a93   (`git rev-parse HEAD` in the QA tree: 11c88706e9bd6de4e4a69c30bc24ebfefa829a93 - equal)
QA agent: claude (claude-opus-5-5)   Implementers: uitk-generator-ci@generator-workflow: claude-sonnet-5-5 medium, uitk-generator-ci@sdk-pin: claude-sonnet-5-5 high (fix-1)
Tree: the UIToolkit integration checkout of chore/packages/s24-packages-catchup

## Acceptance criteria
| Task | Criterion | State | Evidence |
|---|---|---|---|
| uitk-generator-ci | generator tests and staleness gate run on every PR | PASS | `.github/workflows/source-generator.yml:8` `pull_request:` with no branch or path filter; job runs `dotnet test` on the generator tests (line 42-47), asserts total >= 78 and all passed (line 55), runs `python3 build.py --check` (line 77). Local run of the same steps: 78 total, 78 passed, 0 failed; `build.py --check` printed `OK   shipped DLL matches a fresh build`, exit 0 |

## Checks
| Tier | Check | State | Evidence |
|---|---|---|---|
| fast | uitoolkit.codegen-cli/check-metas | PASS | exit 0 |
| fast | uitoolkit.package/check-metas | PASS | exit 0 (shared output) |
| fast | runner/canonical-checkout-guard | PASS | canonical checkout unchanged |
| extended | uitoolkit.codegen-cli/uxml-drift | HUMAN_REQUIRED | not triggered by this change (no *.uxml, *.uxml.g.cs or Editor/Codegen/Core/ paths) |
| extended | uitoolkit.package/release-ready | HUMAN_REQUIRED | not a release change |
| external | uitoolkit.codegen-cli/client-codegen-drift | HUMAN_REQUIRED | external client workflow; not touched by this change |
| external | uitoolkit.package/ci | HUMAN_REQUIRED | runs on the PR (integrator step 4) |
| external | [uitk-generator-ci] new workflow green on its PR | NOT_RUN | no PR exists before integration; verified by `gh pr checks --watch` in integrator step 4 |

Summary of `run-checks.py --repo uitoolkit --tier fast`: PASS 3, HUMAN_REQUIRED 4 (evidence run uitoolkit-20261225T201852-20736-4ab38e62).
No Unity test run; the `unity-test` resource was not needed.

Local generator suite (Windows, .NET SDK 10.0.400, `dotnet --version` in Tools~/SourceGenerator = 10.0.400):
`dotnet test Cuvara.UIToolkit.SourceGenerator.Tests/... --logger trx` - `Passed! - Failed: 0, Passed: 78, Skipped: 0, Total: 78`; TRX Counters total=78 executed=78 passed=78 failed=0.

## Regressions
- Suites outside the owned paths that ran, with counts: check-metas over the whole package (PASS). The generator source and the shipped DLL are unchanged by this branch (diff vs origin/main touches only the workflow, CHANGELOG.md, Tools~/SourceGenerator/README.md, build.py, global.json).

Failing at base: none
Fixed: none

## Edge and failure cases
- TRX assert with a full passing run - extracted the workflow's inline Python and ran it against the local TRX - `total=78 passed=78`, exit 0.
- TRX assert with 77 tests - edited a copy of the TRX - `::error::Only 77 generator tests ran; expected at least 78.`, exit 1.
- TRX assert with one failed test - edited a copy of the TRX (total 78, passed 77) - `::error::1 of 78 generator tests did not pass.`, exit 1.
- TRX assert with no TRX file - empty results directory - `::error::No TRX file found; the generator tests did not run.`, exit 1.
- SDK pin with rollForward disable - global.json requesting a missing SDK (10.0.999) in a temp folder - `dotnet --version` fails (exit 155), so an unpinned SDK cannot be used silently.
- build.py runs dotnet with cwd=HERE (`Tools~/SourceGenerator/build.py:38`), so global.json applies to local rebuilds.

## NOT_RUN
- new workflow green on its PR - `gh pr checks <pr> --watch` - external; the PR is opened in integrator step 4. This is also the first proof that the ubuntu-built DLL equals the shipped Windows-built DLL.

## Findings
- .github/workflows/source-generator.yml:35 nit: the "SDK is pinned" step hardcodes 10.0.400 next to global.json; moving the pin needs two edits. Optional: read the version from global.json. (Already noted by the task review.)
- CHANGELOG.md pre_existing: non-UTF-8 byte 0x97 at offset 28751 (out of scope, reported by the task lead).

QA verdict (recorded): PASS at 11c88706e9.

## Gate
Command: `python3 -B rpg-factory/scripts/factory-pipeline.py gate <plan file>`   Result: NOT READY (Gate: NOT_READY, exit 1)
- Blockers:
  - BLOCKER netcode: fast checks not PASS on the integrated tree: check-metas STALE, headless-tests STALE
  - BLOCKER integration:netcode: no qa verdict
  - BLOCKER unitydots: fast checks not PASS on the integrated tree: check-metas STALE, test-floor-selftest STALE
  - BLOCKER integration:unitydots: no qa verdict
  - BLOCKER nc-vectors-0140: review FAIL at 46b280ae7a
  - BLOCKER nc-main-sync: no review verdict
  - BLOCKER dots-vectors-0140: review FAIL at cd598b5ac8
- Notes for uitoolkit: open (report them): uxml-drift NOT_RUN, client-codegen-drift HUMAN_REQUIRED, release-ready STALE, ci HUMAN_REQUIRED
- Commands the gate printed: not printed - gate NOT_READY. The gate is plan-wide; it has no per-repo mode, so the uitoolkit PR waits for the netcode and unitydots blockers.

## PR
- URL: not opened - gate NOT_READY (integrator step 6: stop)
- Title: not opened
- Base: main   Head: chore/packages/s24-packages-catchup (not pushed)

## CI
Command: `gh pr checks <pr> --watch`
| Check | State | Link |
|---|---|---|
| Source generator / Generator tests and staleness gate | not run - no PR | - |
| ci.yml | not run - no PR | - |

Final state: not run - gate NOT_READY, so the branch was not pushed. "new workflow green on its PR" stays NOT_RUN.

## Cost
- Sessions: 1 integrator session (this one); task sessions are recorded in the uitk-generator-ci lead report
- Models: integrator QA claude-opus-5-5; implementers claude-sonnet-5-5 (medium, high); task verify claude-opus-5-5 high
- Tokens: not recorded

VERDICT: BLOCKED
