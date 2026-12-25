# Cuvara.UIToolkit source generator

The opt-in Roslyn incremental source generator behind `[ObservableProperty]` and `[UICommand]`
(`Runtime/ViewModel/`). The user-facing guide is the "Source generator" section of
`Documentation~/MVVM.md`; this folder is the generator's source and tests.

Unity ignores folders ending in `~`, so nothing here is imported or compiled by Unity. What
Unity loads is the built binary `Runtime/Analyzers/Cuvara.UIToolkit.SourceGenerator.dll`. Its
`.meta` gives it the `RoslynAnalyzer` label with every platform disabled, and that makes Unity
run it for `Cuvara.UIToolkit` and every assembly that references it. The `.meta` is committed and
`build.py` never rewrites it.

| Path | What |
|---|---|
| `Cuvara.UIToolkit.SourceGenerator/` | The generator: netstandard2.0, `Microsoft.CodeAnalysis.CSharp` 4.3.1 (the first version with `ForAttributeWithMetadataName`; Unity 6000.6 compiles with Roslyn 4.10, which loads it). No other dependency, because Unity loads the DLL on its own. |
| `Cuvara.UIToolkit.SourceGenerator.Tests/` | xUnit, net10.0. Snapshot tests, a diagnostic test per id, incrementality, behaviour, and the shipped-DLL equivalence test. |
| `Cuvara.UIToolkit.SourceGenerator.Tests/Snapshots/` | The expected generated source, one `.txt` per snapshot test. Committed. |
| `Directory.Build.props` | Sends `bin/` and `obj/` to the system temp directory (see "Build outputs"). |
| `build.py` | Builds the generator in Release and copies the DLL into `Runtime/Analyzers/`. |

## Requirements

The .NET 10 SDK (`dotnet --list-sdks`). Python 3 for `build.py`.

## Test

```sh
dotnet test "Tools~/SourceGenerator/Cuvara.UIToolkit.SourceGenerator.Tests"
```

Each snapshot test compiles an input at C# 9 (Unity's language version) against small stubs of
`BindableViewModel`, the command types, `BaseScreenViewModel`, `UniTask` and
`CreatePropertyAttribute`. The two attribute sources are the real files from `Runtime/ViewModel/`,
linked into the test project, so they cannot drift. The test runs the generator, compares the
generated source with `Snapshots/<test>.txt` after line-ending normalisation, and asserts that the
output compilation has zero errors and that the generated code has no warnings.

## Update the snapshots

Run this after an intended change to the generated code:

```sh
UPDATE_SNAPSHOTS=1 dotnet test "Tools~/SourceGenerator/Cuvara.UIToolkit.SourceGenerator.Tests"
```

The tests rewrite every snapshot they compare and then pass. Read the diff of `Snapshots/`
before you commit it. A snapshot change is a change to the code that every consumer's ViewModel
compiles.

## Rebuild the shipped DLL

Run this after any change under `Cuvara.UIToolkit.SourceGenerator/`:

```sh
python "Tools~/SourceGenerator/build.py"            # build and copy to Runtime/Analyzers/
python "Tools~/SourceGenerator/build.py" --check    # build and compare; exit 1 when the shipped DLL is stale
```

The build is byte-for-byte reproducible from any commit and any checkout path: the project turns
off the git SHA the SDK would append to `AssemblyInformationalVersion`, turns off SourceLink and
source-control queries, writes no PDB and maps the project path with `PathMap`. So `--check`
prints `OK` at every commit until a generator source changes.

`ShippedDllTests` loads `Runtime/Analyzers/Cuvara.UIToolkit.SourceGenerator.dll` by path and
requires it to generate exactly what the project build generates for the main snapshot inputs.
A generator change committed without a rebuild fails that test. The same test checks that the
DLL references only `netstandard` and the Roslyn assemblies.

## Build outputs

The package has no `.gitignore`. `Directory.Build.props` moves `bin/` and `obj/` of both projects
to `<temp>/cuvara-uitoolkit-sourcegen/<hash of this folder>/`, so a build never leaves output
under the package. To choose another folder, pass `-p:CuvaraSourceGenArtifacts=<dir>` or set the
environment variable of the same name. Never commit a `bin/` or `obj/` folder from here.

## CI

`.github/workflows/source-generator.yml` runs on every pull request and on push to `main` and
`develop`. It runs the generator tests, fails when the TRX shows fewer than 78 tests or any test
that did not pass, and then runs `build.py --check`, so a generator change committed without a
rebuilt DLL fails the pull request. `Tools~/SourceGenerator/global.json` pins .NET SDK
**10.0.400** exactly (`rollForward: disable`): the DLL is byte-compared with a fresh build and the
C# compiler comes from the SDK, so another SDK can produce another DLL. The workflow installs the
SDK from that file, runs every `dotnet` step in `Tools~/SourceGenerator` (the runner image also has
newer SDKs, and only a `global.json` in the working directory makes the muxer choose 10.0.400) and
fails an "SDK is pinned" step unless `dotnet --version` prints exactly `10.0.400`.

The pin applies to local rebuilds too: `build.py` runs `dotnet` from this folder. When 10.0.400 is
not installed, `dotnet` fails with an SDK-not-found error. Install that SDK, or move the pin in
`global.json` together with a rebuilt DLL committed in the same change.
