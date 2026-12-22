# Listing on OpenUPM

`com.cuvara.uitoolkit` is not yet listed on [OpenUPM](https://openupm.com). Until it is, install
from the git URL (see the README `Install` section). This page holds the package file to submit
and the steps.

> **HUMAN GATE: openupm-submission.** A repository owner submits the listing. Agents never open
> the OpenUPM pull request and never fork `openupm/openupm`.

## Package file

Add this as `data/packages/com.cuvara.uitoolkit.yml` in the `openupm/openupm` repository. Values
come from `package.json` (version `0.10.0`, license `MIT`).

```yaml
name: com.cuvara.uitoolkit
displayName: Cuvara UI Toolkit
description: >-
  A standalone UI Toolkit screen layer: view lifecycle, layer/surface parenting into a
  UIDocument, list/grid/multi-template collection adapters, safe-area and panel-scale
  utilities, a back-navigation event source, and an optional DOTS/ECS presentation adapter.
repoUrl: 'https://github.com/Cuvara/UIToolkit'
licenseSpdxId: MIT
licenseName: MIT License
aliases: []
topics:
  - gui
  - dots-and-ecs
  - utilities
hunter: REPLACE_WITH_GITHUB_LOGIN
gitTagPrefix: v
gitTagIgnore: ''
trackingMode: git
minVersion: 0.10.0
readme: 'main:README.md'
createdAt: 0
```

Notes:

- `createdAt` is a placeholder (`0`). Replace it with the submission time in epoch milliseconds
  (for example `date +%s%3N`). The OpenUPM schema requires a number.
- `hunter` is a placeholder (`REPLACE_WITH_GITHUB_LOGIN`). Replace it with the GitHub login of the
  person who opens the pull request.
- `parentRepoUrl` and `image` are optional and omitted. Never set an optional key to `null`.
- `minVersion: 0.10.0` skips the older `v0.x` tags, which predate the Unity 6000.6 baseline.
- The `description` is shortened from `package.json` to keep the file readable.

## Submission steps

1. Fork `openupm/openupm` on GitHub.
2. Add `data/packages/com.cuvara.uitoolkit.yml` with the content above, with `hunter` and
   `createdAt` filled in.
3. Open a pull request against `openupm/openupm`. The OpenUPM bot validates the file.
4. Wait for the build pipeline. It builds each `v*` tag from `minVersion` upward. Fix any failing
   tag and ask the maintainers to rebuild.
5. Verify the listing:

   ```bash
   openupm view com.cuvara.uitoolkit
   openupm add com.cuvara.uitoolkit@0.10.0
   ```

   `openupm add` writes the scoped registry and the dependency into `Packages/manifest.json`. The
   registry needs the scopes `com.cuvara`, `com.cysharp` and `jp.hadashikick`, so the package's
   dependencies (UniTask, VContainer) resolve.
6. Once the listing is live, remove the "submission pending" wording from the README.
