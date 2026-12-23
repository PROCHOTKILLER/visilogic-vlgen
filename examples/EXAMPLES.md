# Input examples for vlgen

Every JSON file in this directory is a complete, neutral input of one generator. The commands assume they are run from the solution directory; the `template*` templates come from the `templates\` directory next to `vlgen.exe`.

| File | Command |
| :--- | :--- |
| `operands.json` | `vlgen operands --input examples\operands.json --output out\operands.csv` |
| `subroutine.json` | `vlgen subroutine --input examples\subroutine.json --output out\Pompa1.vlx` |
| `subroutine-parallel.json` | `vlgen subroutine --input examples\subroutine-parallel.json --output out\Pompa2.vlx` (`parallel` OR groups and several `outputs`) |
| `datatable.json` | `vlgen datatable --input examples\datatable.json --output out\tables.xml` |
| `display.json` | `vlgen display --input examples\display.json --output out\screens.vld` |
| `project-manifest.json` | `vlgen project --manifest examples\project-manifest.json --base project.vlp --output out\project.vlp` |
| `project-ladder-edit.json` | `vlgen project --manifest examples\project-ladder-edit.json --base project.vlp --output out\project.vlp` (editing an existing ladder; names and comments must be adjusted to your own project) |
| `project-ladder-transfer.json` | `vlgen project --manifest examples\project-ladder-transfer.json --base project.vlp --output out\project.vlp` (moving rungs between subroutines, `toSubroutine`; names and comments must be adjusted to your own project) |
| `project-template-startup.json` | `vlgen project --manifest examples\project-template-startup.json --template empty_V350.vlp --output out\new.vlp` (`--template` mode only: the `startup` screen takes over the empty startup screen of the template, and empty rungs of `! Main Routine` are removed before the new one is appended) |
| `project-display.json` | screens for `project-manifest.json` (without a startup screen, because `--base` mode does not accept one) |
| `project-hardware.json` | `vlgen project --manifest examples\project-hardware.json --base project.vlp --output out\project.vlp` (`hardware` section: I/O configuration, EX-A2X modules and Memory Linked IO assignments; the project model must be compatible with the `templates\hwcfg` catalog) |
| `project-new-hardware.json` | `vlgen project --manifest examples\project-new-hardware.json --new V350-35-R34 --io V350-35-RA22 --output out\new.vlp` (new project from a model pack: I/O configuration from `--io`, an IO-DI8-TO8 module at position 1 and one 4-20 mA analog input) |
| `project-legacy-ladder.json` | `vlgen project --manifest examples\project-legacy-ladder.json --new V280 --output out\new_legacy.vlp` (legacy and Compact families: MB/MI operands, a subroutine with a coil, a comparison and a timer, a CALL in `! Main Routine`; without screens, trends, edge contacts and the `hardware` section) |

Verification of the results (exit code 3 on errors):

```powershell
vlgen verify operands --file out\operands.csv
vlgen verify vlx --file out\Pompa1.vlx
vlgen verify datatable --file out\tables.xml
vlgen verify display --file out\screens.vld
```

## Input schemas

- **operands**: `{"operands":[{"address":"MB 22","description":"..."}]}`. Address: type (MB, MI, MF, ML, MDW, I, O, T, C, XB, XI, XL, XDW) and number 0..8191, written as `MB 22` or `MB22`. Description up to 50 characters. System types (SB, SI, SL, SDW) are rejected. Options: `--scan <file.vlx|directory>` fills empty descriptions from subroutines, `--auto-name` gives `Auto_TYPE_address` names to the remaining operands.
- **subroutine**: `name`, `operands[{address, description, preset}]`, `rungs[{comment, elements[], output}]`. Elements: `contact` (kind: no, nc, rising, falling), `compare` (kind: lt, gt, eq, le, ge, ne; left, right), `math` (kind: add, sub, mul, div, mod; left, right, destination), `store` (source, destination), `inc`, `dec` (operand), `linearize` (input, x1, y1, x2, y2, destination), `call` (name). Output (`output`): `coil` (kind: direct, inverted, set, reset, toggle) or `timer`. A constant value is a text that does not start with a letter (e.g. `100`).
  - **OR (`parallel`):** a series element `{"type":"parallel","branches":[{"elements":[...]},{"elements":[...]}]}` (at least 2 branches; a branch contains only `contact` and `compare`; no nesting). The first branch lies in the main row, the next ones below; the group takes the width of the widest branch, and a shorter one is padded with a line. A group can stand anywhere in the `elements` list.
  - **Several outputs (`outputs`):** instead of `output` a rung may have `outputs` (an array; `coil`, `timer`, `store`, `math`, `inc`, `dec`, `call`; `linearize` only as the single output), stacked one under another. Exactly one of the fields `output` and `outputs`; `outputs` with one item is equivalent to `output`.
  - **Rung geometry (since beta.11, native to VisiLogic):** series elements touch without wires (contact 6, coil 6, comparison/math/store/inc/dec 13, CALL 12, linearize 17 columns). The only wire runs from the end of the conditions (`ce`) to the output. A coil and a timer stand in column 30; store, inc, dec are right-aligned to column 36 (X 23), CALL at X 24. Math and linearize (inline block) stand right after the conditions (X = `ce`), without a wire behind them.
  - **Condition limits (`ce`, columns taken before the output):** coil or timer `ce` ≤ 30; store, inc, dec `ce` ≤ 23; CALL `ce` ≤ 24; inline block `ce` + width ≤ 36 (math `ce` ≤ 23, linearize `ce` ≤ 19). Several outputs, all coils: bus in column 30 (`ce` ≤ 30); several outputs with a block: mixed bus in column 22 (`ce` ≤ 22), with lines to the output X (coil X 30, store/inc/dec/math X 23, CALL X 24). After math in a stack of outputs the next row is 14 lower (after other outputs 7 lower). When a rung exceeds the limit, the generator reports an error that states the limit.
  - **Output bus collision:** if the last condition item is an OR group that ends exactly in the bus column (30 or 22) and the rung has several outputs, the generator rejects the rung; shorten the conditions by one item or split the outputs into separate rungs.
  - **Rung height:** `LdrStrips.Height` = max(14, bottom edge of the lowest element + 3); a comparison in row 4 gives 17, math or linearize 21. Files generated before beta.11 (coil in column 74) are flagged by the verifier with warning `VLX038` (generate them again).
  - A rung with an OR group or several outputs takes more than one grid row (`LdrStrips.Height` grows), and the verifiers check that vertical lines have no gaps (`VLX037`, in a project `PRJ125`).
- **datatable**: `tables[{name, rows, partOfProject, readOnly, columns[{name, type, size, format}], data[[...]]}]`. Types: Byte, Integer, UInt16, Long, UInt32, Float, Boolean, String, Timer (or numbers 1..9). Size is the number of characters (String) or array elements. An array cell: `[1,2,3]`. CSV input: the first row holds the headers, the type can be given in the header (`Name:string:20`). `format` is the VisiLogic display format code (default 1). Timer cells take an integer in units of 10 ms or `hh:mm:ss[.cc]`. The `datatable` command writes a `<PLC_DB>` XML file with definitions only (no cell values, no Float, Timer, UInt16 or array columns); the `project` command writes the tables with their values into the `.vlp` (no UInt16 columns).
- **display**: `displays[{name, startup, elements[], jumps[{touch, target}]}]`. Elements: `rectangle`, `line`, `label`, `button`, `numeric`, `bargraph`, `tank`, `gauge`, `trend`, `binarytext`. `binarytext` (since beta.13) has a `font` field (default Small) and state colors `colorOff`/`backgroundOff`, `colorOn`/`backgroundOn` (by default both states are Navy 98 on LightSteelBlue 103; give the highlighted state explicitly); the `color` and `background` fields are an error for it, because the element colors are state 0. The optional `screen` field (`"WIDTHxHEIGHT"`, default `320x240`) sets the resolution: 320x240 (V350, V560, V570, SM35, V-Color), 480x272 (V430, SM43), 800x480 (V700, SM70), 800x600 (V1040, V1210); elements must fit in it (`verify display --screen WxH`). In the `project` command the resolution is compared with the panel of the model (`PRJ038`, `PRJ039`). At most 4 jumps per screen (V350).
  - **Colors** (VisiLogic palette indexes): Red 0, Green 1, Blue 2, Yellow 3, Magenta 4, Cyan 5, White 6, Black 7, Gray 68, SteelBlue 74 (screen background), ButtonRed 96, ButtonGreen 97, Olive 99, Silver/LightGray 100, DarkGray 102, LightSteelBlue 103, ButtonBlue 104, Transparent -1 or any index -1..255.
  - **Default colors:** label black on LightSteelBlue, button white on ButtonBlue, numeric variable white on black, frame black without fill.
  - **Fonts** (`font`): Small (default, cell 13 px, about 6 px per character), Medium (16/7), MediumBold (16/8), Large (20/9), XLarge (24/11), ArialSmall (14/6), ArialLarge (22/11) or a number from tblFonts of the template.
  - **Numeric variable:** `format` (digits `9`, optionally one dot, default `9999`) and `postfix` (e.g. ` %`).
  - **Rules without which VisiLogic will not compile an element:** height ≥ font cell + 1 px; width ≥ number of characters × character width + 2 px (button: + 4 px). A button requires an `operand` (MB bit), and every jump must have a button with the same bit on its screen.

## Use by an AI agent

The global options `--json` and `--dry-run` work anywhere on the command line. With `--json`, stdout receives only one JSON envelope (pure ASCII, non-ASCII characters as `\uXXXX`), also for usage errors and an unknown command.

```powershell
vlgen capabilities --json
vlgen schema subroutine
vlgen subroutine --input examples\subroutine.json --output out\Pompa1.vlx --dry-run --json
vlgen subroutine --input examples\subroutine.json --output out\Pompa1.vlx --json
vlgen verify vlx --file out\Pompa1.vlx --json
```

Recommended flow: (1) `capabilities --json` (architecture, database provider, templates, commands, codes) → (2) `schema <name>` (JSON Schema of the input file) → (3) write the input file → (4) `--dry-run --json` (full validation without writing the result) → (5) the actual call → (6) `verify ... --json`. `--dry-run` applies only to `operands`, `subroutine`, `datatable`, `display`, `project`; for the other commands it is a usage error.

Example envelope (input validation error):

```json
{
  "schemaVersion": 1,
  "tool": "vlgen",
  "version": "2.0.0-rc.1",
  "language": "en",
  "command": "subroutine",
  "ok": false,
  "exitCode": 3,
  "dryRun": false,
  "outputs": [],
  "summary": {},
  "issues": [
    { "severity": "error", "code": "INPUT_INVALID", "message": "no rungs (expected a non-empty 'rungs' array)", "location": "rungs" }
  ],
  "messages": []
}
```

- `ok` is true only for `exitCode` 0 (0 = success, 1 = wrong usage, 3 = execution or verification error).
- `issues[].code`: general codes (`USAGE`, `UNKNOWN_COMMAND`, `INPUT_INVALID`, `JSON_INVALID`, `FILE_NOT_FOUND`, `IO_ERROR`, `ACCESS_DENIED`, `PROVIDER_MISSING`, `DATABASE_ERROR`, `INVALID_DATA`, `INVALID_ARGUMENT`) and codes of the areas with a prefix (`VLX`, `VLD`, `DT`, `OP`, `PRJ`, `INS`, `XRF`, `GIT`, `GRF`, `IMP` and others; the full list is in `capabilities --json`). `issues[].location` points to the place in the input file (e.g. `rungs`) and is sometimes omitted.
- `outputs` contains only files that were actually written (empty with `--dry-run`); `summary` carries the counters of the command.
- Save input files as UTF-8 files (e.g. with a file writing tool), not through a stdin pipe: Windows PowerShell 5.1 corrupts non-ASCII characters in pipes.

### Reading an existing project (`inspect`)

Before adding elements to an existing project, check the used addresses, subroutines and screens. The command only reads the file and also works on a project that is open in VisiLogic:

```powershell
vlgen inspect --file project.vlp --json
vlgen inspect --file project.vlp --section operands,subroutines --json
vlgen inspect --file Pompa1.vlx --section subroutines,operands --json
vlgen inspect --file Screens.vld --section displays,tables --json
```

- Sections: `hardware`, `subroutines`, `operands`, `displays`, `trends`, `tables`, `all` (default; does not include `ladder`) and `ladder` (rungs and elements, see below).
- The result goes to `data`, the counters to `summary`. `data.operands[].ranges` holds the used address ranges (e.g. `0-3,7`), so choose new operands outside them.
- Finding codes: `INS001` (table missing, information), `INS002` (orphaned rungs or elements), `INS003` (unknown operand type), `INS004` (table read error; the rest of the report is still produced), `INS005` (warning: damaged property bag of a screen element), `INS006` (information: a mirror column of a screen element differs from `HMI_Operands`), `INS007` (usage error, exit code 1: `--display` names a screen that does not exist).
- Screen details: `vlgen inspect --file project.vlp --section displays --display 1,Start --json` (Id or name, comma separated; requires the `displays` section). Instead of the summary you get only the selected screens with `details[]`: type, position and size, colors, texts and format from the bag, and the variable, touch and visibility operands. Fields that the schema does not have are omitted.

### Where an operand is used (`xref`)

Before changing or rewiring an operand, check who reads and writes it (read-only):

```powershell
vlgen xref --file project.vlp --operand "MB 257" --json
vlgen xref --file project.vlp --operand "MI 10-14" --operand "O 3" --json
```

- `data.queries[].items[]` contains `operand`, `description`, `powerUp`, `hardwareIo`, `summary {reads, writes, hmiUses}`, `ladder[]` (`subroutine`, `rung`, `element`, `x`, `y`, `pin`, `access`, optionally `inferred`) and `hmi[]` (`source`, `purpose`, `access`, `screen`, `screenName`, `elementId`). The rung number is the same as in `inspect --section ladder`, so enter it directly in the `ladder` section of the manifest.
- Access `read` (contact, comparison, math inputs, MOV source), `write` (coil, MOV destination, result), `read-write` (INC, DEC), `call` (call). For an unknown element code the direction follows from the pin and has `inferred: true` (`XRF001`, one finding per code).
- Information findings: `XRF002` (read only, nobody writes), `XRF003` (write only, nobody reads), `XRF004` (written from the ladder and from the HMI), `XRF005` (several direct coils on one bit). A syntax error in `--operand` is a usage error (exit code 1).

### What changed between two projects (`diff`)

Comparison of two `.vlp` files (read-only, no file is changed):

```powershell
vlgen diff --base old.vlp --file new.vlp --json
vlgen diff --base old.vlp --file new.vlp --section operands,ladder --json
```

- `--section` accepts `operands`, `ladder`, `displays`, `hardware` (comma separated); without it everything is compared. `--dry-run` is a usage error.
- `data.operands` (`added[]`, `removed[]`, `changed[]` with a list of `field/before/after` fields), `data.ladder` (`addedSubroutines[]`, `removedSubroutines[]`, `subroutines[]` with `added`, `removed`, `changed`, `commentChanged`, `moved`), `data.displays` (`added`, `removed`, `renamed`, `elementsAdded`, `elementsRemoved`, `elementsChanged` with a list of fields), `data.hardware` (`plcModel`, elements and Memory Linked IO assignments).
- A `changed` rung has `linesAdded[]` and `linesRemoved[]` in the form `E|type|x|y|dx|dy|flow|pin=operand;...`; `moved` changes only the rung number (`from`, `to`).
- `summary` contains counters per section and `differences` (total). Differences are not an error (exit code 0); identical projects give `differences: 0`.

Outline of the response shape:

```json
{
  "operands": { "added": [{ "type": "MB", "address": 300, "description": "New" }], "removed": [], "changed": [] },
  "ladder": { "addedSubroutines": [], "removedSubroutines": [], "subroutines": [
    { "name": "Main", "added": [], "removed": [], "changed": [], "commentChanged": [], "moved": [{ "stripId": 100, "from": 1, "to": 2 }] } ] }
}
```

### What changed since a commit (`diff --ref`)

The base version comes from git instead of a second file:

```powershell
vlgen diff --ref HEAD --file project.vlp --json          # last commit -> file on disk
vlgen diff --ref v1.4 --file project.vlp --section ladder --json
vlgen diff --ref main --json                             # all changed tracked files of the repository in the current directory
```

- With `--file`, `data` has the same shape as `diff --base` (for `.json`, `.csv` and `.xml`: `linesAdded`, `linesRemoved`, `hunks[]`), and `summary` adds `ref`, `commit` and `path`.
- Without `--file`, `data.files[]` has `path`, `status`, `kind` (`semantic`, `text`, `skipped`) and the differences of each file.
- The setup of `git diff` for `.vlp` files (`textconv`) is described in the README, section "Projects in git".

### Dependencies and impact of a change (`graph`, `impact`)

```powershell
vlgen graph --file project.vlp --operand "MB 257" --json
vlgen graph --file project.vlp --subroutine Pompa1Sterowanie --depth 2 --format mermaid
vlgen impact --base old.vlp --file new.vlp --json
vlgen impact --ref HEAD --file project.vlp --depth 3 --json
```

- `graph`: `data.nodes[]` (`id` such as `operand:MB 257`, `rung:1376`, `screen:39`), `data.edges[]` (`from`, `to`, `kind`, `uses[]`) and `data.unknown[]`. In text mode `--format mermaid` and `--format dot` print only the diagram, so the output can be redirected to a file.
- `impact`: read `summary.risk` and the `IMP` findings first, then `data.outputs[]` (`operand`, `distance`, `via` = the rungs and called subroutines on the way), `data.screens[]`, `data.operands[]` and `data.changes`. Always check `data.unknown[]`: it lists what the project file cannot prove (indirect addressing, external writes over PCOM).

### Ladder of an existing project (`inspect --section ladder` and the `ladder` section of the manifest)

Before editing rungs, read the ladder: rung numbers (from 1, in execution order, Return Strip last), their comments, element type names, positions (`x`, `y`) and operands on the pins:

```powershell
vlgen inspect --file project.vlp --section ladder --subroutine Pompa1Sterowanie --json
```

In `data.ladder[].rungs[]` every rung has `number`, `stripId`, `fingerprint` (the `fp1:...` fingerprint for `rungExpect`), `comment`, `label`, `isReturn`, `height` and `elements[]` (`x`, `y`, `type`, optionally `dx`, `dy`, `flow`, `operands[{pin, operand}]`). An operand has the form `MB 257`, a constant `#100`, a subroutine call `call:<name>`; the pins are `in1`..`in5` and `out1`. In text mode every element is one line. `--subroutine` limits the report to one function.

The `ladder` section of the manifest (`examples\project-ladder-edit.json`) edits an existing subroutine (00_MAIN or a user one; `_Start` and new subroutines from the `subroutines` section are rejected, `PRJ058`). The operations (`op`) refer to rung numbers of the source file, regardless of the order of the operations; every reference to a rung (`rung`, `before`, `after`) contains the number and a guard comment (`PRJ050` on mismatch):

- `delete` (rung), `move` (rung + exactly one of `before`, `after`, `position: "end"`), `insert` (one of `before`, `after`, `position: "end"` + `rungs`), `replace` (rung + exactly one rung in `rungs`; an omitted `comment` keeps the old one), `comment` (rung + `text`), `rebind` (`from`, `to`, optionally `rung`; the same operand class: bit with bit, number with number, T with T, C with C).
- `element` (rung, `at {x, y}`, `expect {type, operand}`, `action`): `set-kind` (`kind` within a family: contacts no/nc/rising/falling, coils direct/inverted/set/reset/toggle, comparisons lt..ne, math add..mod), `set-operand` (`operand`, optionally `pin`), `remove` (a contact or comparison replaced by a line), `insert-before` / `insert-after` (`element`: contact or compare, inserted into an existing horizontal line), `add-parallel` (an OR branch parallel to a range of contacts or comparisons in one row: `at` + `expect` point to the first element of the range, the optional `until` + `untilExpect` to the last one (the same `y`, `until.x >= at.x`; by default the range is one element), `branch` is a non-empty list of contact/compare elements connected in series, wider than the range gives `PRJ055`; the branch lands in a new row below the anchor row, and colliding elements below are shifted down; a range with a coil, a function block or a vertical line 101 inside gives `PRJ055`).
- `rungExpect` (next to `rung`, optional): `{ "stripId": 12, "fingerprint": "fp1:0123456789abcdef" }` with at least one field; take the values from `inspect --section ladder` (the `stripId` and `fingerprint` fields of the rung). The fingerprint does not depend on the comment, label or ElementID/StripID, and changes when an operand, constant value, element type or geometry changes. A mismatch aborts the whole plan with code `PRJ043` (also with `--dry-run`, no file is created); `rungExpect` without `rung` or with `insert` is a manifest error. The notation example is only schematic: read the real fingerprint from your own project.
- Return Strip cannot be a target or an `after` anchor (`PRJ052`); a `before` anchor on Return Strip means the end of the subroutine. A rung with a label gives warning `PRJ053`. Add an OR branch to an existing rung with the `add-parallel` action (not `insert-before`/`insert-after`); a full rung with OR can also be inserted with the `insert` or `replace` operation (a rung in the same format as in the `rungs` section of a subroutine).
- Moving a rung to another subroutine (`examples\project-ladder-transfer.json`): `move` with the optional `toSubroutine` field (name of an existing subroutine: 00_MAIN or a user one). The rung keeps its StripID, elements and links; only the owner changes. `rung` refers to the source subroutine (of the `ladder` item), and `before`/`after` to the numbering of the **target** subroutine; `position: "end"` inserts at the end of the target, `before` on the target Return Strip is also the end, `after` on the target Return Strip gives `PRJ052`. The target does not need its own `ladder` item; if it has one, the transfers and its own operations go into one edit. The order of several rungs moved before the same anchor matches the order in the manifest. `PRJ059` (error): the target does not exist, is a new subroutine from the `subroutines` section, is `_Start`, is the same subroutine, or the moved rung has a label. An anchor in the target that is removed or moved by a structural operation gives `PRJ051`. Limitation: jumps to labels are not scanned, so moving a rung that a jump leads to requires a manual check. `diff` shows such rungs as `ladder.transferred` (not as removed and added), and `--json` has `summary.rungsTransferred`.
- Codes: `PRJ050` guard comment or rung number, `PRJ051` conflict of operations (e.g. the same rung in two structural operations or a subroutine twice in `ladder`), `PRJ052` Return Strip protected, `PRJ053` rung with a label changed, `PRJ054` element not found or type/operand not matching `expect`, `PRJ055` element edit not supported (another family, no room, junction), `PRJ056` incompatible operand class in `rebind`, `PRJ057` `rebind` without matches, `PRJ058` function not editable.

### Full project (`project`)

One command adds operands, new subroutines, rungs to existing subroutines, HMI screens, trends and Data Tables to a .vlp project. The manifest (`examples\project-manifest.json`) has optional sections: `operands`, `subroutines`, `append`, `displays`, `trends`, `dataTables`, `hardware`, `trendHistoryLimit`; `file` paths are relative to the manifest directory. Exactly one of `--base <project.vlp>` (changes in a copy of an existing project), `--template <empty.vlp>` (an empty project created in VisiLogic for the given PLC model) or `--new <model>` (an empty project built from a model pack, see "Project from scratch" below). Screens with `startup: true` are allowed only in `--template` and `--new` mode (in `--base` it is error `PRJ032`), which is why the example uses `project-display.json` without a startup screen.

```powershell
vlgen schema project
vlgen project --manifest examples\project-manifest.json --base project.vlp --output out\project.vlp --dry-run --json
vlgen project --manifest examples\project-manifest.json --base project.vlp --output out\project.vlp --json
vlgen project --manifest examples\project-manifest.json --template empty_V350.vlp --output out\new.vlp --force
vlgen verify project --file out\project.vlp --json
```

- `--sign auto|com|none` (default `auto`): a new function in a `.vlp` requires the project signature (ProjectTable 58) through VisiLogic COM, available only in an x86 process (`capabilities --json`, field `comSigning`). Without a signature, new subroutines go to `<output>.<name>.vlx`; the `.vlp` file then does not contain the new functions. Data Tables are always written into the `.vlp` file.
- The example manifest is neutral and on an existing project it may collide with used addresses (`PRJ011`, `PRJ012`, `PRJ014`). Before writing to a project, pick free addresses based on `vlgen inspect`.
- The result file cannot be the source file; an existing result file and side files require `--force`. The source is never modified.
- Trend in the `trends` section: the required `run` field is the MB bit that runs the trend (the "Run" bit of a VisiLogic trend, stored in the column `Trends.EraseHistoryOpAddress`), e.g. `"MB 120"`. The change 0 → 1 clears the history and starts recording, 1 keeps recording, 1 → 0 stops and keeps the history. A bit that stays 0 records nothing, so for a continuous trend give the operand `"powerUp": "2"` (SET at power-up) or set the bit in the ladder or on a screen; `verify project` reports a bit that nothing in the project sets as `PRJ139` (warning). The `eraseHistory` field of the beta versions no longer exists: rename it to `run`. The optional `descriptionOperand` (e.g. `"MI 112"`) sets the trend description operand; without it vlgen writes 0/0 (type and address), as in versions up to beta.11.
- Screen elements of type `trend` can point to a trend from the `trends` section with the `trend` field (name). In the `display` command the `trend` field is ignored (warning `DISPLAY_TREND_IGNORED`).
- Planning codes: `PRJ010` address out of range, `PRJ011` operand written more than once (warning), `PRJ012` description overwritten, `PRJ013` touch operand other than MB, `PRJ014` touch MB bit also written in LAD (warning; intended only when LAD clears the bit after handling it), `PRJ020` subroutine already exists, `PRJ021` call of a subroutine that does not exist, `PRJ022` unknown trend, `PRJ023` screen name taken, `PRJ024` trend history limit, `PRJ025` trend name taken, `PRJ026` identifier range exceeded, `PRJ027` trend template, `PRJ028` trend too small, `PRJ030` subroutine exported to `.vlx`, `PRJ031` rung skipped, `PRJ032` startup in a base project, `PRJ033` more than one `startup` screen in `--template` mode, `PRJ034` the startup screen of the template is not empty (has HMI elements), `PRJ035` (information) empty template rungs removed from a function to which the plan appends rungs, `PRJ040` (information) Data Tables written into the project, `PRJ044` Data Table name taken, `PRJ045` Data Tables cannot be written (unreadable block, format limit or UInt16 column), `PRJ046` (warning) Data Table setting adjusted or to be checked (read-only follows `partOfProject`; only the Timer setpoint is stored). `verify project` reports a damaged Data Tables block, CRC or cell data as `PRJ138`.
- The `hardware` section (`examples\project-hardware.json`): `ioConfiguration` (I/O configuration model), `modules[{position 1..8, model | remove}]`, `memoryLinked[{position 0..8, ioGeneralIndex, mode, operands[], filter, units | remove}]`; `position` 0 is the I/O configuration, 1..8 a module (state after the changes from `modules`). `mode` is a code from `AvailableOptions` of the channel (`vlgen hardware show <model>`) or a name (`0-10V`, `4-20mA`, `PT100`, `TC-J`, `Counter`, `Frequency`); the number of operands must equal `OperandsCount` of the channel, and the operand type must be one of its allowed types. Only `HW_Elements`, `HW_Elements_Operands` and `LdrOperands` are written. Digital I/O addresses: the I/O configuration from 0, a module at position `p` from `16 * (p + 1)`. Codes: `PRJ060` unknown or wrong class of model, `PRJ061` incompatible with the unit, `PRJ062` invalid position, `PRJ063` unknown channel, `PRJ064` invalid mode, `PRJ065` invalid operands, filter or units, `PRJ066` (warning) Memory Linked assignments removed, `PRJ067` inputs or outputs used in LAD/HMI disappear, `PRJ068` (information) no change or described I/O operands kept, `PRJ069` the project has no unit or no I/O configuration, `PRJ070` two assignments on one physical high-speed input or output (`DestOperand` of the channel in the catalog, e.g. HSC and HSC with reload on input 0, or PWM and stepper control on output 0) or a channel assigned twice; VisiLogic rejects this on Build All with the message “duplicate definition”. `PRJ070` is an error when the manifest creates the conflict, and a warning when it is already in the base file and the manifest does not touch it (remove the redundant assignment with a `remove` entry). The hardware catalog (`templates\hwcfg`) is loaded only for a manifest with a `hardware` section.
- `--template` mode: a screen with `startup: true` does not create a new page, it takes over the empty startup page of the template (its `Id`, GUID and DLU row, which gets `TopicType` 3); jumps to this screen point to its `Id`. Empty rungs (without elements, comment and label, other than Return Strip) in `! Main Routine` and in user subroutines to which the `append` section adds rungs are removed; functions covered by the `ladder` section and `_Start` are not touched. In `--json` the fields `summary.startupReplaced` (bool) and `summary.emptyRungsRemoved` (number) describe these changes.
- Editing existing screens (`displays.operations`, `examples\project-hmi-edit.json`; `--base` mode, screens of the base project): a list of operations `relabel` (text of a button, label, two-state `texts`), `rebind` (variable, touch or visibility operand, `purpose`), `move`, `resize`, `style` (`font`, `flat3D` 0..3, `color`, `background`), `remove`, `clone` (a new element, optionally on another `display` screen; a button with touch requires `touchOperand`) and `rename-display`. An element is pointed to by `element` (Id from `inspect --section displays` or the `@alias` of an element cloned in the same manifest); `expect` (type, text, position, operand) is mandatory for an Id and on mismatch rejects the whole plan with code `PRJ072`. Codes: `PRJ071` element or screen not found, `PRJ072` `expect` mismatch, `PRJ073` operation not supported for the element, `PRJ074` touch operand collision on a screen, `PRJ075` geometry outside the screen, `PRJ076` no free DLU slot, `PRJ077` invalid screen name, `PRJ078` operation on a removed element, `PRJ079` invalid alias, `PRJ080` element property mismatch. The changes run in the same transaction as the rest of the manifest, pages and elements get “dirty” bits; `--dry-run` writes nothing. In `--json` the counters `summary.hmiElementsEdited`, `hmiElementsRemoved`, `hmiElementsCloned`, `displaysRenamed`.

```json
{ "displays": { "operations": [
  { "op": "relabel", "element": 9, "expect": { "type": "button", "text": "START" }, "text": "RUN" },
  { "op": "clone", "element": 10, "expect": { "type": "button", "text": "STOP" }, "display": "3_Alarmy", "x": 8, "y": 192, "alias": "stop2", "touchOperand": "MB 50" },
  { "op": "relabel", "element": "@stop2", "text": "STOP 2" }
] } }
```

### Project from scratch (`project --new`, `model import`, `model list`)

Instead of a ready empty `--template` project you can use a **model pack** (`<Id>.vlmodel.json.gz`: the Jet schema and starter data of an empty project). A pack is imported once from an empty project created in VisiLogic for the given model; then `project --new` builds the database from the pack.

```powershell
vlgen model import --file empty_V350.vlp --json
vlgen model list --json
vlgen project --new V350-35-R34 --output out\empty.vlp --json
vlgen project --manifest examples\project-template-startup.json --new V350-35-R34 --output out\new.vlp --dry-run --json
vlgen project --manifest examples\project-template-startup.json --new V350-35-R34 --output out\new.vlp --force --json
```

- `model import --file <empty.vlp|.udb> [--output <directory>] [--id <Id>] [--force]`: the default directory is `templates\models`; an existing pack is overwritten only with `--force` (`MOD001`). The Id follows from `HW_Elements`: `Cpu` alone without an I/O configuration, `Io` when it starts with `Cpu` (e.g. `V350-35-R34`), otherwise `Cpu_Io` (e.g. `V-1210_V200-18-E1`); `--id` replaces the computed Id. After writing there is a self-check (building the database from the pack, importing again, comparing): differences are `MOD010` and exit code 3. `summary`: `id`, `plcModel`, `cpu`, `io`, `databaseVersion`, `tables`, `views`, `rows`, `manifestSupported`, `manifestMissing`, `packBytes`, `selfCheckDifferences`. The pack contains neither the project path (`ProjectTable` 24 empty) nor compilation artifacts: the `Events` log and `DownloadDLUs` rows outside the template slots (`TemplateGuid = false`; VisiLogic stores in them, among others, the path and the Windows account name). Build All recreates them. Import only empty projects.
- `model list`: packs from `templates\models` (`summary.models[]`: `id`, `cpu`, `io`, `databaseVersion`, `manifestSupported`); the same data is in `capabilities --json` (`data.models`).
- `project --new <model>`: `<model>` is the Id, Cpu or Io of a pack (case-insensitive); mutually exclusive with `--base` and `--template`. `--manifest` is optional: without it only the empty project itself is created (with verification). With a manifest the same pipeline as `--template` runs (the `startup` screen takes over the empty startup screen of the model). `summary.mode` = `new`, additionally `model`, `modelDatabaseVersion` and `builderWarnings`.
- `PRJ036`: the schema of the model pack (`--new`) or of the source project (`--base`, `--template`) does not contain the tables or columns needed to write the manifest (the list is in the message, it depends on the schema family), nothing was written. The empty project itself without a manifest is still created.
- `PRJ037` (warning): the verifier did not read the database of an empty `--new` project from a model with an incomplete schema; the file matches the pack checked during `model import`. Confirm by opening it and running Build All in VisiLogic. Since 2.0.0-beta.12 the verifier reads the legacy schema (`PRJ126`), so this code appears only on an unexpected read error.
- `PRJ038` (error): screens prepared for a larger resolution (`screen` field) than the panel of the controller model; the screens are not planned, nothing was written. Change `screen` and the element layout.
- `PRJ039` (warning): screen resolution smaller than the panel (the screens occupy the top left corner) or a controller model without a known resolution (screens checked only against the `screen` field). `summary.panelModel` and `summary.panelScreen` show the model and the panel resolution.
- `--io <I/O configuration model>` works only with `--new` and is merged with `hardware.ioConfiguration` of the manifest (a different value in both places is a usage error). Example: `vlgen project --manifest examples\project-new-hardware.json --new V350-35-R34 --io V350-35-RA22 --output out\new.vlp --json`. A project without a GeneralType 2 row (e.g. `--new V-570 --io V200-18-E3B`) gets the I/O configuration inserted through the same path as a replacement; `PRJ069` appears only when the project has no unit row.
- `--dry-run` with `--new` without a manifest and `--io` checks the pack and the schema gate and does not build the database; with a manifest or `--io` it builds the database in memory, plans the changes and writes nothing.
- Hardware verification (`verify project`, also after `project`): `PRJ127` error (physical I/O conflict or a channel assigned twice), `PRJ128` warning (I/O used in the ladder or HMI without a hardware row), `PRJ129` warning (operand shared by channels), `PRJ130` error (invalid channel, mode or operand type), `PRJ131` layout of the unit, I/O configuration and modules, `PRJ132` info (checks skipped: catalog missing or model not in the catalog). `summary.warnings`/`summary.errors` count all findings of the result, `summary.verifyWarnings` only the verification warnings.
- Other codes: `MOD011` database build warning (e.g. a relation without enforcement written without DAO), `MOD020` model without manifest support (import warning), `MOD030` unreadable file in the model directory.

### Hardware catalog (hardware)

The `hardware` command reads (read-only) the VisiLogic hardware catalog: the `HW Cfg\*.ini` files from VisiLogic 9.09.0001 are in `templates\hwcfg` next to `vlgen.exe` (units, I/O configurations and snap-ins, expansion modules). It does not use Jet databases.

```powershell
vlgen hardware list --type io --compatible-with V350-35 --json
vlgen hardware show V350-35-RA22 --json
```

- `hardware list [--type all|unit|io|module|other] [--compatible-with <model>] [--catalog <directory>]`: `summary.elements[]` with the fields `model`, `caption`, `generalType`, `kind`, `panelFamily`, `expansionsPort`, `internalAdapter`, `digitalInputs`, `digitalOutputs`, `memoryLinkedIos` (count) and `description`; `kind` is `Unit`, `IoConfiguration`, `ExpansionModule`, `IntegratedUnit`, `Umi` or `Unknown`. `--type`: `unit` (Unit and IntegratedUnit), `io`, `module`, `other` (Umi and Unknown).
- `hardware show <model>` (or `--model <model>`): the full element, `summary.memoryLinkedIos[]` (`index`, `ioGeneralIndex`, `generalType`, `kind`, `ioIndexForType`, `availableOptions[]`, `operandsCount`, `destOperand`, `operands[]`) and `summary.compatible[]` (models). The model is looked up by `ElementModel`, then by file name, case-insensitive.
- Compatibility is a heuristic based on the ini file fields: for a unit, I/O configurations with the same `PanelFamily` and expansion modules when the unit has an expansion port (`ExpansionsPort` 1); for an I/O configuration, units with the same `PanelFamily`. Known limitation: the meaning of Memory Linked IO kinds 6, 9 and 11 and of the less common `availableOptions` codes is not confirmed on reference projects, so these codes remain numbers.
- Codes: `HWC001` catalog missing (error, exit code 3), `HWC002` unreadable file or parse error (warning; among others two vendor files `V130-33-TR20.ini` and `V350-35-TR20.ini` have a section header without `]`, which the parser tolerates), `HWC003` duplicate model, `HWC004` mismatching number of Memory Linked IO (warnings), `HWC010` model not found (error, code 3), `HWC011` invalid value of `--type` (code 1). `capabilities --json` reports the catalog state in `data.hardwareCatalog`.
- The `hardware` command only reads the catalog; to assign an I/O configuration, modules and Memory Linked IO in a project, use the `hardware` section of the manifest (see "Full project" above).

### Sample program with full logic and screens (`demo-zbiornik/`)

The `examples/demo-zbiornik/` directory contains a complete demonstration program: a simulation of a tank with a pump and a valve. The logic is shared, and the screens are separate for each panel resolution.

| File | Contents |
| :--- | :--- |
| `symulacja.json` | The `Symulacja` subroutine (10 rungs): 0.5 s clock (T10), pump SET/RESET with min/max conditions (comparisons), OR for switching off, valve, level INC/DEC, fill cycle counter, fill time alarm, emergency lockout and reset |
| `manifest-<WxH>.json` | Operands with `powerUp`, the subroutine from the file, 2 rungs in `! Main Routine` (Start/Stop with latching and OR, call of `Symulacja`), the `TrendPoziom` trend (its `run` bit MB 48 is set at power-up, so it records all the time), screens from `ekrany-<WxH>.json` |
| `ekrany-<WxH>.json` | 4 screens: `1_Glowny` (startup: bargraph, states, START/STOP, lockout), `2_Ustawienia` (min/max/limit with keypad), `3_Alarmy` (alarm, lockout, RESET), `4_Trend`; navigation with buttons MB 1-4 |

| Manifest | Models (`project --new`) |
| :--- | :--- |
| `manifest-320x240.json` | `V350-35-R34`, `V560-60`, `V-570`, `SM35-J-T20`, `V-Color` |
| `manifest-480x272.json` | `V430-J-R34`, `SM43-J-T20` |
| `manifest-800x480.json` | `V-700`, `SM70-J-T20` |
| `manifest-800x600.json` | `V-1040`, `V-1210_V200-18-E1` |

```powershell
vlgen project --manifest examples\demo-zbiornik\manifest-480x272.json --new SM43-J-T20 --sign com --output out\demo_SM43.vlp --json
```

- COM signing (`--sign com`, vlgen x86 on a workstation with VisiLogic) is needed because the manifest adds a subroutine. Without COM the subroutine goes to a separate `.vlx` (`PRJ030`), and the call rung is skipped (`PRJ031`).
- Expected warnings: `PRJ011` (MB 43, MB 44, MB 46, MI 40, MI 45 written in several SET/RESET/INC/DEC rungs, on purpose) and `PRJ035` (empty template rungs removed).
- Models of the Compact (V130) and legacy (V120, V230, V260, V280, V290, V530) families support the manifest to the extent described in the “Schema families” paragraph below.

#### Schema families

The manifest scope depends on the database schema of the project (`DatabaseVersion`):

- **Current** (154/156, e.g. V350, V430, V570): full manifest scope.
- **C, Compact** (313, V130): operands, subroutines, `append` with CALL calls, the `ladder` section and new monochrome HMI screens; editing existing screens (`displays.operations`) and trends are not supported (`PRJ042`).
- **D, Legacy** (28, V120, V230, V260, V280, V290-B20, V530): operands, subroutines, `append` with CALL, the `ladder` section and new monochrome HMI screens; screen edits and trends give `PRJ042`, edge contacts (rising/falling) also `PRJ042` (no `RiseFallTbl` table), and the `hardware` section ends with `PRJ036` (no hardware tables). Example: `examples\project-legacy-ladder.json`.
- **Monochrome screens (C and D):** 128x64 (V120, V130, V230), 240x64 (V260), 320x240 (V280, V290, V530; touch). Elements: `label`, `line`, `rectangle`, `numeric`, `binarytext` and, on touch panels, `button`; no colors. `font` is a number from the project font table. Jumps (max. 10 per screen) need no button and may use an MB bit or an SB bit (`"operandType": "SB"`). Examples: `manifest-ekran-v130.json` with `ekran-v130.json`, `manifest-ekran-v280.json` with `ekran-v280.json` (with buttons).

```powershell
vlgen project --manifest examples\manifest-ekran-v130.json --new V130-33-RA22 --output out\demo_V130.vlp --json
vlgen project --manifest examples\manifest-ekran-v280.json --new V280-18-B20 --output out\demo_V280.vlp --json
```
- `PRJ042` (error): a manifest feature is not available in the project schema; the message names the element (`displays`, `trends`) or the subroutine and rung number of the edge contact. Nothing was written.

### Project verification (`verify project`)

- Verifier codes (`verify project`, also run after writing): `PRJ100` summary, `PRJ101` not a ZIP archive, `PRJ102` database missing, `PRJ110`-`PRJ120` consistency of rungs, operands, HMI, DLU and calls (`PRJ112`: a subroutine and the main routine have exactly one Return Strip at the end, the module start `_Start` has none), `PRJ121` trend history, `PRJ122` signature not matching the pattern from `ProjectTable 121` or the CRC of the function table (VisiLogic rejects the file, Error 20101025), `PRJ123` signature checked only against the pattern (without VisiLogic COM; a full check requires COM), `PRJ124` two elements (other than lines 100/101) in the same grid cell of one rung, `PRJ125` (warning) vertical junction line (101) not touching an element or a line of the neighboring row, `PRJ126` (information) database schema without the `DownloadDLUs` registry or GUID columns (legacy family, DatabaseVersion 28: V120, V230, V260, V280, V290-B20, V530), so checks `PRJ114`, `PRJ116`-`PRJ119` were skipped, and the remaining ones (rungs, Return Strip, operands, calls, geometry, signature) were performed. A verification error after writing gives code 3 and a message not to open the file in VisiLogic.
- HMI layout checks: `PRJ133` (warning) a text, variable or button whose Dx/Dy is smaller than the text in the element font requires (a 3D element requires `+8`/`+7` px, flat static text `+2` px, no margin on monochrome panels), `PRJ134` (warning) the element font is not in the project font table (`tblFonts`, on monochrome panels `Fonts`), `PRJ135` (warning) overlapping elements of one screen (pairs with different visibility operands are alternative elements and are skipped), `PRJ136` (error) the mirror columns `TouchOprndAddr` and `VisibleOpAddr` differ from `HMI_Operands`, `PRJ137` (error) the same touch bit in two elements of one screen. A schema without the needed columns skips these checks and reports `PRJ126`.
- Trends: `PRJ139` (warning) nothing in the project can set the `run` bit of a trend (no SET at power-up, no ladder or HMI write), so the trend records nothing. PCOM, indirect addressing or a block write that starts at another address may still set the bit; vlgen cannot see that.
