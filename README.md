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
```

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
