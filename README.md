# visilogic-vlgen

`vlgen` is a command-line tool (.NET 10) that generates, edits, inspects and verifies **Unitronics VisiLogic** project elements for Vision PLCs (tested on V350-35-R34):

- operand sheets (`.csv`, CP1250, 8192 rows),
- ladder subroutines (`.vlx`), including OR branches and parallel outputs,
- Data Tables (`.xml`),
- HMI displays (`.vld`),
- full projects (`.vlp`): adding operands, subroutines, rungs, displays and trends, and editing existing ladder rungs in a copy of the project.

Every generator has a matching `verify` command, and `inspect` reads an existing project without modifying it. The source project is never overwritten: results always go to a new file.

> CLI messages and code comments are in Polish. The JSON result envelope (`--json`) uses stable ASCII codes.

## Branches

| Branch | Content |
| :--- | :--- |
| `main` | Accepted release (currently `2.0.0-beta.10`) |
| `test` | Working version; changes land here first |
| `legacy` | Previous PowerShell generators (`v1.0.0`), no longer developed |

## Requirements

- Windows, **x86 process only** (the VisiLogic database format needs the 32-bit `Microsoft.Jet.OLEDB.4.0` provider). A 64-bit process exits with `UNSUPPORTED_ARCHITECTURE`.
- Project signing after adding a subroutine (`ProjectTable 58`) needs the VisiLogic COM library on the same machine. Without it, new subroutines are exported as `.vlx` files for import.
- Building from source: Visual Studio 2026 / .NET 10 SDK.

## Download

The portable build (self-contained single-file `vlgen.exe` with `appsettings.json` and `templates\`) is attached to each [release](../../releases). No .NET installation is needed.

## Usage

```powershell
vlgen capabilities --json                      # environment check: architecture, provider, templates, COM signing
vlgen schema project                           # JSON Schema of an input file
vlgen inspect --file project.vlp --json        # read-only structure dump
vlgen subroutine --input def.json --output sub.vlx
vlgen project --manifest m.json --base project.vlp --output project_TEST.vlp --dry-run --json
vlgen project --manifest m.json --base project.vlp --output project_TEST.vlp --sign com --json
vlgen verify project --file project_TEST.vlp
vlgen model import --file empty_V350.vlp       # one-time: save the model pack (schema + starter data) to templates\models
vlgen model list --json                        # model packs available for --new
vlgen project --new V350-35-R34 --output new_project.vlp --json                        # empty project from a model pack
vlgen project --manifest m.json --new V350-35-R34 --output new_project.vlp --json      # new project with manifest content
```

### Projects from scratch (`project --new`)

`vlgen` can create a project for any PLC model without a hand-made template project. A **model pack** (`<Id>.vlmodel.json.gz`, the Jet schema and starter data of an empty project) is imported once from an empty project created in VisiLogic with `model import`, then `project --new <model>` rebuilds the project database from it. `<model>` is the pack `Id`, or its CPU or I/O name (case-insensitive); an ambiguous name lists the candidate `Id` values.

- `model import --file <empty.vlp|.udb> [--output <dir>] [--id <Id>] [--force]` writes the pack (default `templates\models`) and runs a self-check: the database is rebuilt from the saved pack, imported again and compared; differences end with exit code `3` (`MOD010`). The source file is never modified. The project path stored by VisiLogic (`ProjectTable` 24) is cleared in the pack; `project --new` writes the output path there. Build artifacts of a compiled source are dropped too (the compiler log in `Events` and `DownloadDLUs` rows outside the template slots, one of which stores the project path and the Windows account name); VisiLogic recreates them on **Build All**. Import only empty projects.
- The release ships packs for 18 models (`model list`): V350-35-R34, V430-J-R34, V-570, V-700, V-1040, V-1210, V560, SM35, SM43, SM70, V-Color, V130 and the legacy V120/V230/V260/V280/V290-B20/V530. V130 and the legacy models support only empty projects (`MOD020`).
- `project --new` is mutually exclusive with `--base` and `--template`; `--manifest` is optional (without it the result is an empty project). With a manifest the same pipeline as `--template` runs; a model whose schema lacks tables or columns needed for writing a manifest fails with `PRJ036`. An empty project (no manifest) from such a model is still written; the PRJ1xx verifier cannot read that schema, so it reports warning `PRJ037` instead of verifying it.
- `--dry-run` with `--new` validates the pack and the schema gate but does not build the database.
- The result is always verified (`verify project`). Open it in VisiLogic and run **Build All** before downloading to a PLC.
- HMI screen resolution depends on the model: the display file has a `screen` field (default `320x240`): 320x240 V350/V560/V570/SM35/V-Color, 480x272 V430/SM43, 800x480 V700/SM70, 800x600 V1040/V1210. `project` compares it with the panel of the controller model (`PRJ038` error when the screens are larger than the panel, `PRJ039` warning when smaller or the model is unknown), `verify display --screen WxH` checks element bounds against that resolution, and `model list` shows the screen of each model.

Global options: `--json` (result envelope for scripts and AI agents), `--dry-run` (plan only, nothing is written). Exit codes: `0` success, `1` usage error, `3` invalid input or verification errors.

Input examples and schemas: [`examples/`](examples/) (`PRZYKLADY.md`).

Always open the generated project in VisiLogic and run **Build All** before downloading it to a PLC.

## Build

Run from the repository root (the only `.slnx` file there is used):

```powershell
dotnet build
dotnet test
dotnet publish src/VisiLogicGenerators.Cli -p:PublishProfile=Portable-x86   # -> publish\vlgen-x86-portable\
```

Local configuration overrides go to `src/VisiLogicGenerators.Cli/appsettings.Local.json` (ignored by Git) or environment variables (`VisiLogicDatabase__Provider`, `VisiLogicDatabase__Password`).

## Layout

```text
src/VisiLogicGenerators.Core   formats, planners, writers, verifiers (library)
src/VisiLogicGenerators.Cli    vlgen command-line tool (win-x86)
tests/VisiLogicGenerators.Tests xUnit tests (no Jet provider required)
examples/                      neutral input examples
```

## License

MIT
