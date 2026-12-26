# visilogic-vlgen

`vlgen` is a command-line tool (C#) that generates, edits, inspects and verifies **Unitronics VisiLogic** project elements for Vision PLCs (tested on V350-35-R34):

- operand sheets (`.csv`, CP1250, 8192 rows),
- ladder subroutines (`.vlx`), including OR branches and parallel outputs,
- Data Tables (`.xml` definitions for import into VisiLogic, or tables with values written directly into a project, see [Data Tables](#data-tables)),
- HMI displays (`.vld`),
- full projects (`.vlp`): new projects from scratch or changes in a copy of an existing one: operands, subroutines, rungs, screens, trends, Data Tables and the hardware configuration, and edits of existing rungs and screens.

Every generator has a matching `verify` command. `inspect`, `xref`, `diff`, `graph` and `impact` read existing projects (also versions stored in git) without modifying them. The source project is never overwritten: results always go to a new file.

> **This is the compatibility branch for Windows 7 SP1 and 8.1.** It builds the same program for **.NET Framework 4.8**, because .NET 10 does not support these systems. On Windows 10 and 11 use the regular version from the [`main`](../../tree/main) branch. Ready-made packages of both are in the same [release](../../releases/latest) under the same version number; the file for this branch is `vlgen-<version>-net48-x86.zip`.

What changed between versions, with upgrade notes: [`CHANGELOG.md`](CHANGELOG.md).

> CLI texts are available in English, German and Polish (see [Language](#language)). The JSON result envelope (`--json`) uses stable ASCII codes.

## Branches

| Branch | Content |
| :--- | :--- |
| `main` | Accepted release (currently `2.0.0`) |
| `test` | Working version; changes land here first |
| `compatibility/net48` | The same program for .NET Framework 4.8 (Windows 7 SP1 and 8.1). Changes come from `test` by merge, never the other way round |
| `legacy` | Previous PowerShell generators (`v1.0.0`), no longer developed |

## Requirements

- **Windows 7 SP1, 8.1, 10 or 11**, 32-bit or 64-bit. Windows 7 without Service Pack 1 and Windows 8.0 are not supported, because .NET Framework 4.8 cannot be installed on them.
- **[.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48)**. Windows 10 from version 1903 and Windows 11 already contain it. Windows 7 SP1 needs the updates KB4490628 and then KB4474419 first, because the newer packages are signed with SHA-2 only. Do not use .NET Framework 4.8.1: it does not support Windows 7 and 8.1.
- **x86 process only** (the VisiLogic database format needs the 32-bit `Microsoft.Jet.OLEDB.4.0` provider). A 64-bit process exits with `UNSUPPORTED_ARCHITECTURE`.
- Project signing after adding a subroutine (`ProjectTable 58`) needs the VisiLogic COM library on the same machine. Without it, new subroutines are exported as `.vlx` files for import.
- File paths of at most 259 characters. .NET Framework does not open longer ones; keep projects in a short folder path.
- Building from source: Visual Studio 2026 or the .NET 10 SDK (only as a build tool) on Windows 10 or 11.

Microsoft no longer supports Windows 7 and 8.1. Keep such a computer away from the internet.

> **Status of the tests:** the unit tests and the generation of complete projects run on a current Windows with .NET Framework. A trial run on Windows 7 showed no problems. The program has not been tested on Windows 8.1 yet.

## Download

The file `vlgen-<version>-net48-x86.zip` of a [release](../../releases/latest), and the artifact `vlgen-net48-x86` of every successful CI run of this branch, contain a folder with `vlgen.exe`, its libraries, `appsettings.json` and `templates\`. Copy the whole folder: `vlgen.exe` does not start without the libraries next to it.

## Usage

```powershell
vlgen capabilities --json                      # environment check: architecture, provider, templates, COM signing
vlgen schema project                           # JSON Schema of an input file
vlgen inspect --file project.vlp --json        # read-only structure dump
vlgen inspect --file project.vlp --section ladder --json                      # rungs with stripId and fingerprint (for rungExpect)
vlgen inspect --file project.vlp --section displays --display 1,Start --json  # element details of selected screens
vlgen xref --file project.vlp --operand "MB 257" --operand "MI 10-14" --json  # where operands are used (ladder, HMI, hardware)
vlgen diff --base old.vlp --file new.vlp --json                               # what changed between two projects (operands, ladder, screens, hardware)
vlgen diff --base old.vlp --file new.vlp --section operands,ladder --json     # only selected sections
vlgen diff --ref main --file project.vlp --json                               # the same comparison against a version stored in git
vlgen impact --base old.vlp --file new.vlp --json                             # what the changes reach: operands, screens, physical outputs, risk
vlgen graph --file project.vlp --operand "MB 257" --depth 2 --format mermaid  # dependency graph around an operand, subroutine or screen
vlgen subroutine --input def.json --output sub.vlx
vlgen project --manifest m.json --base project.vlp --output project_TEST.vlp --dry-run --json
vlgen project --manifest m.json --base project.vlp --output project_TEST.vlp --sign com --json
vlgen verify project --file project_TEST.vlp
vlgen model import --file empty_V350.vlp       # one-time: save the model pack (schema + starter data) to templates\models
vlgen model list --json                        # model packs available for --new
vlgen project --new V350-35-R34 --output new_project.vlp --json                        # empty project from a model pack
vlgen project --manifest m.json --new V350-35-R34 --output new_project.vlp --json      # new project with manifest content
vlgen project --new V350-35-R34 --io V350-35-RA22 --output new_project.vlp --json      # new project with another I/O configuration (GT2)
```

### Inspecting screens, cross-references and rung guards

- `inspect --section displays` lists screens (Id, name, element and jump counts, page GUID when the schema has the column). With `--display <id|name>[,...]` it returns only the selected screens with per-element details: type, geometry, colors, texts and format from the property bag, and the variable, touch and visibility operands. Fields missing in the schema (older families) are omitted. `INS005` (warning) means a damaged property bag, `INS006` (info) a mirror column that differs from `HMI_Operands`, `INS007` an unknown screen (usage error, exit code 1). `--display` requires the `displays` section.
- `xref --file <project> --operand "<type> <address>[-<address>]"` (repeatable; types MB SB MI SI ML SL MF SF I O T C MDW SDW, up to 8192 addresses per query) is read-only. For each operand it returns the description, power-up value, hardware I/O assignment, ladder uses (subroutine, rung number as in `inspect --section ladder`, element, pin, access `read`/`write`/`read-write`/`call`) and HMI/trend uses. For an element code the tool does not know, the direction is inferred from the pin and marked `inferred: true` (info `XRF001`, once per code). `XRF002` and `XRF003` flag operands that are only read or only written, `XRF004` operands written by both ladder and HMI, `XRF005` several direct coils on one bit. A malformed `--operand` is a usage error (exit code 1).
- `inspect --section ladder` adds `stripId` and `fingerprint` (`fp1:` plus 16 hex digits) to every rung. The fingerprint does not change with the comment, label or database ids, and changes with an operand, a constant value, an element type or the geometry. Put them in `rungExpect` next to `rung` in a `ladder` operation (`{ "stripId": 12, "fingerprint": "fp1:..." }`, at least one field); a mismatch rejects the whole plan with `PRJ043`, also under `--dry-run`, and nothing is written.
- `move` in a `ladder` operation accepts an optional `toSubroutine` (an existing 00_MAIN or user subroutine): the rung keeps its StripID, elements and links and only changes owner. `before`/`after` then refer to the target subroutine's numbering, and `position: "end"` appends to it. Invalid targets (missing, `_Start`, same subroutine, a new subroutine from the manifest, a labelled rung) fail with `PRJ059`. `diff` reports such rungs as `ladder.transferred`; `--json` adds `summary.rungsTransferred`. Example: `examples/project-ladder-transfer.json`.

- `diff --base <a.vlp> --file <b.vlp> [--section operands,ladder,displays,hardware] --json` is read-only and compares two projects (neither file is modified; `--dry-run` is a usage error). Operands are matched by type and address (added, removed, changed description, power-up value, reference counts, hardware I/O). Subroutines are matched by name and rungs by `stripId`: a rung is `changed` when its fingerprint differs (with the canonical `E|type|x|y|dx|dy|flow|pin=operand;...` lines present only on one side), `commentChanged` when only the comment differs, and `moved` when its number differs. Screens are matched by Id (renames) and elements by element Id with a list of changed fields; hardware elements by type/rail/position and Memory Linked IO by element, kind and index. The summary carries per-section counters and `differences` (total); finding differences is not an error (exit code 0).
- `verify project` also checks HMI element layout: `PRJ133` (warning) a text, variable or button whose Dx/Dy is smaller than the text in the element font needs (3D elements need `+8`/`+7` px, flat static text `+2` px), `PRJ134` (warning) a font missing from `tblFonts`, `PRJ135` (warning) overlapping elements of one screen (pairs with different visibility operands are alternatives and are skipped), `PRJ136` (error) mirror columns `TouchOprndAddr`/`VisibleOpAddr` that differ from `HMI_Operands`, `PRJ137` (error) one touch bit used by two elements of the same screen (VisiLogic rejects it on Build All). Schemas without the needed columns skip these checks and report `PRJ126`.

### Projects in git (`diff --ref`, `textconv`)

`vlgen` reads versions stored in git with the `git` found in `PATH` (read-only; commits, branches and pushes stay in git).

- `diff --ref <branch|tag|commit> --file <file>` compares the committed version (base) with the file on disk. `.vlp`, `.vlx`, `.vld` and `.udb` give the same result as `diff --base`, `.json`, `.csv` and `.xml` a line comparison. `--ref` and `--base` exclude each other.
- `diff --ref <ref>` without `--file` compares every changed tracked file of the repository in the current directory; `data.files[]` has one entry per file. Added and deleted files are only listed, other file types are skipped (`GIT006`, info), and a file that cannot be compared is reported as `GIT007` (exit code 3) without stopping the others. Untracked files are not included.
- `textconv <file>` prints a stable, sorted text of a project, so `git diff`, `git log -p` and `git show` can display changes of the binary files. Set it up once per repository (`vlgen` in `PATH`, or the full path with forward slashes):

  ```gitattributes
  *.vlp diff=vlp -merge
  *.vlx diff=vlp -merge
  *.vld diff=vlp -merge
  ```

  ```powershell
  git config diff.vlp.textconv "vlgen textconv"
  git config diff.vlp.cachetextconv true          # required in practice: reading a project takes about a second per version
  git update-ref -d refs/notes/textconv/vlp       # after every vlgen update: drops the texts cached by the previous version
  ```

  `-merge` keeps git from merging the binary projects; choose one side and repeat the other change with a `project` manifest. With Git LFS, `lockable` prevents parallel edits. Git runs `textconv` through `sh`, which the MinGit package does not contain; use the full Git for Windows.
- Codes: `GIT001` git not found, `GIT002` not a git repository, `GIT003` unknown ref, `GIT004` the file does not exist in the ref, `GIT005` git reported an error.

### Dependency graph and impact (`graph`, `impact`)

Both commands are read-only and deterministic.

- `graph --file <project> [--operand "<type> <address>[-<address>]"] [--subroutine <name>] [--display <id|name>] [--depth <n>] [--format json|mermaid|dot]` returns the nodes (operand, rung, subroutine, HMI element, screen, Data Table, I/O channel, `ref` = trend or curve) and edges (`read`, `write`, `call`, `load`, `jump`, `display`, `touch`, `io`, `contains`) around the selected targets; without a target it returns the whole project. The targets are repeatable, `--depth` counts the edges from them (default 1). Edges follow the data flow and use the same access rules as `xref`.
- `impact (--base <old.vlp> | --ref <ref>) --file <new.vlp> [--depth <n>]` starts from the differences of `diff` and lists the changed rungs and elements, the affected operands with their producers and consumers before and after, the affected screens, and the physical outputs reached within `--depth` rungs (default 2, `distance` 0 = written by a changed rung). `summary.risk` is `high` with `IMP001`, `IMP003` or `IMP004`, `medium` with `IMP002`, `IMP005`, `IMP007` or outputs beyond the depth (`summary.outputsBeyondDepth`), `low` for any other change and `none` without changes. Subroutine calls are followed to the outputs (a changed call condition reaches the outputs of the called subroutine); jumps, early returns and a changed rung order are not, so check them in `data.changes`.
- Findings: `IMP001` (warning) a changed rung writes a physical output, `IMP002` outputs reached indirectly, `IMP003` (warning) new double direct coil, `IMP004` (warning) a rung that did not write outputs before now does, `IMP005` (warning) an operand lost its last producer but is still used, `IMP006` an operand lost its last consumer, `IMP007` (warning) new I/O without hardware, `IMP008` an operand newly written by both ladder and HMI, `IMP009` an operand that indirect addressing may also touch.
- What the project file cannot prove is reported and never omitted: `GRF001` unknown element code, `GRF002` indirect addressing (vectors, load/store indirect), `GRF003` external writes over PCOM/SCADA (always present), `GRF004` Data Table blocks without a readable table reference. The risk level is a sorting aid, not a safety assessment.

### Data Tables

- `project` writes the tables of the `dataTables` manifest section, with their cell values, into the `.vlp` file (`PRJ040`, info). Existing tables are kept and new tables are added after them. A name already used in the project or in the manifest is rejected (`PRJ044`). A project whose Data Tables cannot be read or extended, or a column of type UInt16 (the project format has none, use Integer or UInt32), is rejected with `PRJ045`. `PRJ046` (warning) reports a setting that was adjusted or needs a check in VisiLogic: the read-only flag follows `partOfProject`, and only the setpoint of a Timer value is stored.
- `datatable` writes a `<PLC_DB>` XML file for the VisiLogic Data Tables import. It holds definitions only, without cell values (warning `DATATABLE_XML_NO_DATA`), and accepts no Float, Timer, UInt16 or array columns (VisiLogic imports an array column but cannot open the tables afterwards, `DT016` in `verify datatable`). VisiLogic imports non-ASCII names as `?` (warning `DATATABLE_XML_NON_ASCII`). XML files in the old `<DataTables>` format must be generated again.
- `inspect` lists the tables of a project with their columns and row counts, and `verify project` checks the stored block, its CRC and the size of the cell data (`PRJ138`).

### Projects from scratch (`project --new`)

`vlgen` can create a project for any PLC model without a hand-made template project. A **model pack** (`<Id>.vlmodel.json.gz`, the Jet schema and starter data of an empty project) is imported once from an empty project created in VisiLogic with `model import`, then `project --new <model>` rebuilds the project database from it. `<model>` is the pack `Id`, or its CPU or I/O name (case-insensitive); an ambiguous name lists the candidate `Id` values.

- `model import --file <empty.vlp|.udb> [--output <dir>] [--id <Id>] [--force]` writes the pack (default `templates\models`) and runs a self-check: the database is rebuilt from the saved pack, imported again and compared; differences end with exit code `3` (`MOD010`). The source file is never modified. The project path stored by VisiLogic (`ProjectTable` 24) is cleared in the pack; `project --new` writes the output path there. Build artifacts of a compiled source are dropped too (the compiler log in `Events` and `DownloadDLUs` rows outside the template slots, one of which stores the project path and the Windows account name); VisiLogic recreates them on **Build All**. Import only empty projects.
- The release ships packs for 18 models (`model list`): V350-35-R34, V430-J-R34, V-570, V-700, V-1040, V-1210, V560, SM35, SM43, SM70, V-Color, V130 and the legacy V120/V230/V260/V280/V290-B20/V530. See "Schema families" below for what a manifest may contain on V130 and the legacy models.
- `project --new` is mutually exclusive with `--base` and `--template`; `--manifest` is optional (without it the result is an empty project). With a manifest the same pipeline as `--template` runs; a model (or, with `--base`/`--template`, a source project) whose schema lacks tables or columns needed for writing a manifest fails with `PRJ036`. An empty project (no manifest) from such a model is still written and verified.
- `verify project` reads the database schema first. On the legacy schema (DatabaseVersion 28, no `DownloadDLUs` registry and no GUID columns) it runs the ladder, operand, call, geometry and signature checks, skips `PRJ114` and `PRJ116`-`PRJ119`, and reports info `PRJ126`.
- `--io <I/O configuration model>` works only with `--new` and is merged into `hardware.ioConfiguration` of the manifest (a different value in both places is a usage error); the same section drives modules and Memory Linked IO (example: `examples/project-new-hardware.json`). A project without a GeneralType 2 row (for example V-570 with `--new V-570 --io V200-18-E3B`) gets the I/O configuration inserted the same way as a replacement; `PRJ069` is reported only when the project has no unit row. Trends in the manifest require the MB bit that runs the trend in `run` (for example `MB 120`): 0 to 1 clears the history and starts recording, 1 records, 1 to 0 stops. A bit that stays 0 records nothing, so set it at power-up (operand with `"powerUp": "2"`), in the ladder or on a screen; `verify project` reports a bit that nothing sets as `PRJ139` (warning). The key `eraseHistory` of the beta versions was removed. The optional `descriptionOperand` (`MI n`) sets the trend description operand.
- `--dry-run` with `--new` validates the pack and the schema gate. Without a manifest and `--io` it does not build the database; with them it builds the database in memory, plans the changes and writes nothing.
- **Schema families.** The manifest scope depends on the database schema: Current (DatabaseVersion 154/156) supports everything; Compact (313, V130) and Legacy (28, V120/V230/V260/V280/V290-B20/V530) support operands, subroutines, `append` with CALL, the `ladder` section and new monochrome HMI screens. Editing existing screens (`displays.operations`) and trends are not supported there and fail with `PRJ042`; on Legacy, edge contacts (rising/falling) also fail with `PRJ042` and a `hardware` section with `PRJ036`. Example: `examples/project-legacy-ladder.json`.
- The result is always verified (`verify project`). Open it in VisiLogic and run **Build All** before downloading to a PLC.
- HMI screen resolution depends on the model: the display file has a `screen` field (default `320x240`): 320x240 V350/V560/V570/SM35/V-Color, 480x272 V430/SM43, 800x480 V700/SM70, 800x600 V1040/V1210. `project` compares it with the panel of the controller model (`PRJ038` error when the screens are larger than the panel, `PRJ039` warning when smaller or the model is unknown), `verify display --screen WxH` checks element bounds against that resolution, and `model list` shows the screen of each model. Monochrome panels (`project` command only) use 128x64 (V120/V130/V230), 240x64 (V260) or 320x240 (V280/V290/V530); they support `label`, `line`, `rectangle`, `numeric`, `binarytext` and, with touch, `button`, without colors. Examples: `examples/manifest-ekran-v130.json` and `examples/manifest-ekran-v280.json`.

### Editing existing HMI screens (`displays.operations`)

With `--base`, the manifest `displays.operations` list edits screens that already exist in the project: `relabel`, `rebind`, `move`, `resize`, `style`, `remove`, `clone` and `rename-display`. An element is addressed by its database `Id` (see `inspect --section displays`) or by `@alias` of an element cloned earlier in the same manifest. Every operation on an `Id` needs an `expect` guard (type, text, position, operand); a mismatch rejects the whole plan with `PRJ072`, also under `--dry-run`. Other codes: `PRJ071` target not found, `PRJ073` unsupported operation, `PRJ074` touch operand collision, `PRJ075` geometry outside the screen, `PRJ076` no free DLU slot, `PRJ077`-`PRJ080` invalid name, alias, removed element or property mismatch. All changes run in the same transaction as the rest of the manifest, pages and elements get their dirty bits, and `--dry-run` writes nothing. The `--json` summary adds `hmiElementsEdited`, `hmiElementsRemoved`, `hmiElementsCloned` and `displaysRenamed`. Example: `examples/project-hmi-edit.json`.

```json
{ "displays": { "operations": [
  { "op": "relabel", "element": 9, "expect": { "type": "button", "text": "START" }, "text": "RUN" },
  { "op": "move", "element": 3, "expect": { "type": "label", "x": 10, "y": 32 }, "x": 14, "y": 32 }
] } }
```

### Hardware catalog (`hardware`)

`vlgen hardware` is a read-only view of the VisiLogic hardware catalog: the `HW Cfg\*.ini` files of VisiLogic 9.09.0001 shipped in `templates\hwcfg` (units, I/O configurations and snap-ins, expansion modules). It does not touch Jet databases.

```powershell
vlgen hardware list --type io --compatible-with V350-35 --json   # I/O configurations compatible with the V350-35 unit
vlgen hardware show V350-35-RA22 --json                          # ports, memory-linked I/O (kind, options, operands), compatible elements
```

- `hardware list [--type all|unit|io|module|other] [--compatible-with <model>] [--catalog <dir>]` and `hardware show <model> [--catalog <dir>]` (the model is matched by `ElementModel`, then by file name, case-insensitive; an unknown model gives `HWC010`).
- Compatibility is a heuristic: for a unit, I/O configurations with the same `PanelFamily` and, when the unit has an expansion port, the expansion modules; for an I/O configuration, units with the same `PanelFamily`. Known limitation: the meaning of the memory-linked I/O kinds 6, 9 and 11 and of the less common option codes is not confirmed on reference projects, so these codes stay numbers.
- Problems of the catalog are reported as `HWC001` (directory missing, error), `HWC002` (unreadable file or parse problem), `HWC003` (duplicate model) and `HWC004` (memory-linked I/O count mismatch). `capabilities --json` summarises the catalog in `data.hardwareCatalog`.
- The catalog is also used by the `hardware` section of the `project` manifest (below).

#### Hardware section of the project manifest

The optional `hardware` section of the `project` manifest selects the I/O configuration (GT2), the expansion modules on the EX-A2X rail (positions 1-8) and the Memory Linked IO assignments. Example: `examples/project-hardware.json`.

```json
{ "hardware": {
    "ioConfiguration": "V350-35-RA22",
    "modules": [ { "position": 1, "model": "IO-AI4-AO2" }, { "position": 3, "remove": true } ],
    "memoryLinked": [ { "position": 1, "ioGeneralIndex": 1, "mode": "0-10V", "operands": [ "MI 41" ], "filter": "medium" } ] } }
```

- `ioConfiguration` replaces the I/O configuration; `modules` adds, replaces (`model`) or removes (`remove: true`) the module at `position` 1..8; `memoryLinked` assigns (`mode`, `operands`, optional `filter` 0..3 or `medium`, `units`) or clears (`remove: true`) a channel of the element at `position` (0 = I/O configuration, 1..8 = module, after the changes of `modules`). `mode` is an option code of the channel (`AvailableOptions`) or a known name (`0-10V`, `4-20mA`, `PT100`, `TC-J`, `Counter`, `Frequency`).
- Only `HW_Elements`, `HW_Elements_Operands` and `LdrOperands` are written, in the same transaction as the rest of the manifest. Digital I/O of a module at position `p` start at address `16 * (p + 1)`; the I/O configuration starts at 0.
- Replacing or removing an element drops its Memory Linked assignments (`PRJ066`, warning). Digital I/O that disappear but are used in the ladder or on HMI screens are an error (`PRJ067`); described `LdrOperands` rows outside the new range are kept (`PRJ068`, info).
- Codes: `PRJ060` unknown or wrong class of model, `PRJ061` incompatible with the unit, `PRJ062` invalid position, `PRJ063` unknown channel, `PRJ064` invalid mode, `PRJ065` invalid operands, filter or units, `PRJ066`-`PRJ068` as above, `PRJ069` the project has no unit or no I/O configuration row, `PRJ070` two Memory Linked assignments on one physical high-speed input or output (catalog `DestOperand`, e.g. HSC and HSC with reload on input 0, or PWM and stepper control on output 0) or one channel assigned twice; VisiLogic rejects both at Build All with "duplicate definition". `PRJ070` is an error when the manifest creates the conflict and a warning when it already exists in the base file and the manifest does not touch it. A project whose schema lacks `HW_Elements`/`HW_Elements_Operands` columns fails with `PRJ036` only when the manifest has a `hardware` section.

#### Hardware checks in `verify project`

When the project has the `HW_Elements` and `HW_Elements_Operands` tables, `verify project` (and the verification after `project`) also checks the hardware, using the catalog from `templates\hwcfg`:

- `PRJ127` (error) two Memory Linked assignments on one physical high-speed input or output, or one channel assigned twice; `PRJ128` (warning) digital I/O (`I n`, `O n`) used in the ladder or on HMI screens without a hardware row; `PRJ129` (warning) one operand shared by several channels; `PRJ130` (error) invalid channel (unknown index, mode outside `AvailableOptions`, wrong operand type); `PRJ131` layout of the units, I/O configuration and modules (positions 1..8, duplicates, orphaned operand rows, element incompatible with the unit); `PRJ132` (info) checks skipped (catalog missing or unreadable, model outside the catalog).
- `summary.warnings` and `summary.errors` of `project` count all findings of the result; `summary.verifyWarnings` holds the warnings of the verification alone.

Global options: `--json` (result envelope for scripts and AI agents), `--dry-run` (plan only, nothing is written). Exit codes: `0` success, `1` usage error, `3` invalid input or verification errors.

Input examples and schemas: [`examples/`](examples/) ([`EXAMPLES.md`](examples/EXAMPLES.md)).

Always open the generated project in VisiLogic and run **Build All** before downloading it to a PLC.

## Language

English is the base language; the console texts (help, errors, messages) are available in English, German and Polish (`en`, `de`, `pl`). The language is chosen in this order: the global option `--lang <en|de|pl>`, then the environment variable `VLGEN_LANG`, then the system UI language, then English. An unsupported `--lang` value is a usage error (exit code `1`); an unsupported `VLGEN_LANG` value is ignored.

The JSON envelope carries the active language in the `language` field, and `capabilities` lists the supported ones in `languages`. Command names, option names, finding codes, exit codes and JSON property names are never translated, so scripts and AI agents should rely on codes and JSON fields, not on message text.

## Build

Run from the repository root (the only `.slnx` file there is used):

```powershell
dotnet build
dotnet test
dotnet publish src/VisiLogicGenerators.Cli/VisiLogicGenerators.Cli.csproj -c Release -o publish/vlgen-net48-x86
```

**Security updates:** Windows Update services .NET Framework, but not the .NET libraries shipped in the folder (`System.Text.Json`, `Microsoft.Extensions.*` and others). A fix in one of them needs a new version in `Directory.Packages.props` and a new package.

Local configuration overrides go to `src/VisiLogicGenerators.Cli/appsettings.Local.json` (ignored by Git) or environment variables (`VisiLogicDatabase__Provider`, `VisiLogicDatabase__Password`).

## Layout

```text
src/VisiLogicGenerators.Core   formats, planners, writers, verifiers (library)
src/VisiLogicGenerators.Cli    vlgen command-line tool (x86)
tests/VisiLogicGenerators.Tests xUnit tests (no Jet provider required)
compat/                        the few .NET 10 features that neither .NET Framework 4.8 nor the Polyfill package has
examples/                      neutral input examples
```

## License

MIT

See [LICENSE](LICENSE).

## Contributing and security

- [Contributing](CONTRIBUTING.md)
- [Reporting vulnerabilities](SECURITY.md)
- [Code of conduct](CODE_OF_CONDUCT.md)
