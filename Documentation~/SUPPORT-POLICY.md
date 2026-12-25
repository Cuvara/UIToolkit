# Support policy

This page states what `com.cuvara.uitoolkit` supports, what its CI tests, and how to report a
problem. It covers:

- the [support window](#support-window);
- the [compatibility rows](#compatibility-matrix), the [Unity floor](#unity-floor) and the
  [CI pins](#ci-pins);
- the [tested configurations](#tested-configurations);
- the [platforms](#platforms);
- [issue reporting](#reporting-an-issue).

Every support claim names the CI job, test assembly or document that backs it. A claim with no
such evidence is marked **not verified**.

The compatibility rows come from the canonical record
[PACKAGE-COMPATIBILITY.md](https://github.com/Cuvara/rpg-mmo-server/blob/develop/backend/docs/PACKAGE-COMPATIBILITY.md)
and from the client's `Packages/manifest.json`. The canonical record is "As of 2026-12-22" and
is stale: it lists `com.cuvara.uitoolkit` `v0.10.0` as current. The current row below is read
from the client directly (see [Compatibility matrix](#compatibility-matrix)). When the canonical
record is updated, it wins on any difference. It also has the commit behind each cell.

This page describes `com.cuvara.uitoolkit` `0.14.1` (tag `v0.14.1` = commit `5230074`).

## Support window

Applies to every row below and to every package in the matrix:

- The **latest minor** (`0.N`) is supported.
- The **previous minor** (`0.N-1`) gets fixes until the next minor (`0.N+1`) ships.
  Example: with netcode `0.57` latest, `0.56` gets fixes until `0.58` ships.
- All four packages are pre-1.0: **any minor may break**. Before moving a pin across a
  minor, read the package's `CHANGELOG.md` entry for that release. Where a release has
  migration notes they sit in that entry (UnityDots: `### Migration` subsections; Netcode:
  inline under a **BREAKING** item; UIToolkit: `Documentation~/MIGRATION-0.8.md` for 0.8,
  `MIGRATION-0.12.md` for 0.12 and `MIGRATION-0.13.md` for 0.13).
  SGL changes are in `Shared.GameLogic/CHANGELOG.md`.
- An engine contract MAJOR bump is a breaking change for any customer SGL; a MINOR bump is
  additive.

The Unity floor (see [Unity floor](#unity-floor)) is part of the window: a package minor does
not support an editor below its floor.

For this package, the migration notes are the entries of [CHANGELOG.md](../CHANGELOG.md) and
these pages:

- [MIGRATION-0.8.md](MIGRATION-0.8.md) for 0.8;
- [MIGRATION-0.12.md](MIGRATION-0.12.md) for 0.12 (MVP to MVVM);
- [MIGRATION-0.13.md](MIGRATION-0.13.md) for 0.13. 0.13 removed the presenter API, so the
  package is **MVVM only** ([MVVM.md](MVVM.md)). Move every screen on 0.12.1 first, then take
  0.13.

## Compatibility matrix

| Engine contract | SGL tag | com.cuvara.netcode | com.cuvara.dots | com.cuvara.uitoolkit | Status |
|-----------------|---------|--------------------|-----------------|----------------------|--------|
| **0.4** | `sgl-v0.14.0` | `v0.57.0` | `v0.35.1` | `v0.12.0` | **Current** (client pin) |
| 0.2 | `sgl-v0.10.0` | `v0.53.0` | `v0.35.0` | `v0.10.0` | Superseded |
| 0.1 | `sgl-v0.9.0` | `v0.53.0` | `v0.35.0` | `v0.10.0` | Superseded 2026-12-09 |

A row means the client pinned that set of versions together in `Packages/manifest.json`. It does
not mean this package's CI ran against that set. See [CI pins](#ci-pins).

Evidence for the **Current** row: `Packages/manifest.json` of IndieRPGMMOAdventure `origin/develop`
at `4e802cf`. The SGL tag `sgl-v0.14.0` is engine contract 0.4, from rpg-mmo-server `763e2c15`.
The client pinned `com.cuvara.uitoolkit` `v0.12.0` in `ec3cd09`. The two older rows are copied
from the canonical record and are kept as history.

**`0.14.1` is not yet pinned by the client.** No row pairs `com.cuvara.uitoolkit` `0.14.1` with
the sibling packages, so `0.14.1` with `com.cuvara.netcode`, `com.cuvara.dots` and
Shared.GameLogic is **not verified**. The `v0.12.0` row is the last verified set. 0.13 removed the
presenter API ([MIGRATION-0.13.md](MIGRATION-0.13.md)), so a client on `v0.12.0` needs the
migration before it moves to `0.14.1`.

## Unity floor

| Package | `package.json` `"unity"` | Source |
|---------|--------------------------|--------|
| com.cuvara.uitoolkit `0.14.1` | `6000.6` | UIToolkit tag `v0.14.1` = commit `5230074`, `package.json` |

**Unity floor is 6000.6** for the three client packages.

This package's CI runs Unity `6000.6.7f1` in every Unity job (`.github/workflows/ci.yml`, matrix
`unityVersion`). No other editor version is tested. Other 6000.6 patch releases and later editors
are **not verified**.

## CI pins

| Package CI | Pins | Current row | Lag | Source |
|------------|------|-------------|-----|--------|
| UIToolkit | none | n/a | n/a | UIToolkit tag `v0.14.1` = commit `5230074`, CI installs the package as `file:../package` and pins no sibling package |

This package's CI pins no sibling package. It therefore tests no combination with
`com.cuvara.netcode`, `com.cuvara.dots` or Shared.GameLogic. Behaviour with those packages is
**not verified** by this package's CI.

## Tested configurations

Source: `.github/workflows/ci.yml` and [CI.md](CI.md). Every Unity job runs Unity `6000.6.7f1` on
`ubuntu-latest`. The package's own dependencies are `com.cysharp.unitask` 2.5.11,
`jp.hadashikick.vcontainer` 1.18.0 and `com.unity.modules.uielements` 1.0.0 (`package.json`).

| CI job | Optional packages the job adds | What runs |
|--------|--------------------------------|-----------|
| `Validate package` | none (no Unity) | `package.json`, standalone, USS prefix, CHANGELOG, `.meta`, asmdef checks; the Figma validator CLI on fixtures; the Python self-tests |
| `Compile and test samples` | `com.unity.entities` 6.6.0 | compiles every declared sample, then runs the PlayMode tests under `Samples~/<Name>/Tests/`: `Cuvara.UIToolkit.Samples.SocialChat.Tests` and `Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests`. The job fails if a sample test assembly is missing from the results, ran zero tests or had a failure |
| `Unity Tests` | `com.unity.entities` 6.6.0 | EditMode and PlayMode (`testMode: all`): `Cuvara.UIToolkit.Editor.Tests`, `Cuvara.UIToolkit.Tests`, `Cuvara.UIToolkit.Flow.Tests`, `Cuvara.UIToolkit.Motion.Tests`, `Cuvara.UIToolkit.Prototype.Tests`, `Cuvara.UIToolkit.Ecs.Tests` |
| `Figma connector tests` | `com.unity.entities` 6.6.0, `com.unity.ui.figma` 0.3.0-exp.1 | EditMode only: `Cuvara.UIToolkit.Editor.Tests`, `Cuvara.UIToolkit.Motion.Tests`, and the gated `Cuvara.UIToolkit.Editor.Figma.Tests` |
| `Install probe (documented)` | none added | compiles the package from the documented install; runs no tests |
| `Install probe (bare)` | none added | informational: compiles with no scoped registry; expected to fail |

The test assembly per job comes from section 1 of [RELEASE-TEST-MATRIX.md](RELEASE-TEST-MATRIX.md).
That page does not list the two sample test assemblies; `.github/workflows/ci.yml` and the sample
pages ([SOCIAL-CHAT-SAMPLE.md](SOCIAL-CHAT-SAMPLE.md),
[SOCIAL-FRIENDS-GUILDS-SAMPLE.md](SOCIAL-FRIENDS-GUILDS-SAMPLE.md)) are the evidence for them. The
matrix page also has the case counts, which this page does not copy. Counts change with every test.

Optional dependencies:

- `com.unity.entities` 6.6.0 is the tested version. It enables `Cuvara.UIToolkit.Ecs.Tests` and the
  ECS sample (`Unity Tests`, `Compile and test samples`). Other versions are **not verified**.
- `com.unity.ui.figma` 0.3.0-exp.1 is the tested version (`Figma connector tests`). Other versions
  are **not verified**. A version outside the `versionDefines` expression compiles as "no
  connector" ([RELEASE-TEST-MATRIX.md](RELEASE-TEST-MATRIX.md), section 2).
- With no `com.unity.ui.figma`, the ungated suites are the evidence: `Unity Tests`, including
  `FigmaIsolationTests`.

## Platforms

| Platform | Evidence | Status |
|----------|----------|--------|
| Editor, Linux, Mono | the CI jobs above | tested |
| Editor, Windows or macOS | none | **not verified** |
| Standalone players | none | **not verified** |
| Android (IL2CPP), WebGL, iOS | none | **not verified** |
| Real devices, real input, real rendering | none | **not verified** |
| Real Figma import | none | **not verified** |

Why these are not verified:

- [CI.md](CI.md), "What CI still does not prove": no device and no rendering, no real input, no
  smooth frames, no IL2CPP and no stripping, samples compiled and tested only where they ship
  tests (no sample scene is played), no real Figma import.
- [RELEASE-TEST-MATRIX.md](RELEASE-TEST-MATRIX.md), "Known gaps": CI renders with a software
  rasteriser, so the `PrototypeTransitionTests` checks that sample a running transition report
  **inconclusive**. They run to a verdict only in an Editor with a GPU. The connector itself
  (import, write-back, Pipeline commands) is not exercised by any automated test.

## Reporting an issue

Open an issue at <https://github.com/Cuvara/UIToolkit/issues>.

First check the [support window](#support-window). An issue on a version outside it is answered
by asking you to upgrade.

Include:

- the package version or git tag;
- the Unity editor version;
- the optional packages and their versions (`com.unity.entities`, `com.unity.ui.figma`);
- the host DI setup, if it matters;
- the platform and the scripting backend;
- a minimal repro;
- the expected and the actual result;
- for a Figma problem, the `FIG0xx` codes from the validator
  ([FIGMA-VALIDATION.md](FIGMA-VALIDATION.md)).

Do not report a security problem in a public issue. Use GitHub private vulnerability reporting
(the Security tab of the repository). If it is not available, open an issue that asks for a
private contact and gives no details of the problem.
