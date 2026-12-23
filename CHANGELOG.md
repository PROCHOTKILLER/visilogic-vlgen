# Changelog

Versions of `vlgen`, newest first. Every version before 2.0.0 is a pre-release. Issue codes, command names and JSON keys are stable within 2.x; `vlgen capabilities --json` lists all codes.

## 2.0.0

First stable release of the .NET 10 tool. The program is the same as 2.0.0-rc.1; only the version number and the documentation changed. When upgrading from beta.15, read the notes of beta.16 and rc.1 below.

### Known limitations

- No results of a test on a physical controller are recorded for this version (trends, compare rungs, Data Tables, monochrome screens). It was checked with `verify` and automated tests. Run Build All in VisiLogic and try the project on a spare PLC or simulator before you use it on a machine.
- The German texts have not been reviewed by a German speaker yet.
- `verify operands` gives the warning `OP003` three times for every generated sheet, because three factory descriptions of system bits contain quotation marks. The warning can be ignored for these rows.
- `PRJ011` names the operand by its type number, for example type 3 address 11 for `MI 11`.

## 2.0.0-rc.1

Release candidate of 2.0.0: no new commands, only corrections and documentation.

### Changes to check when upgrading

- **Trend bit renamed (breaking):** the manifest key `eraseHistory` of a trend was removed, use `run`. The bit runs the trend: 0 to 1 clears the history and starts recording, 1 records, 1 to 0 stops and keeps the history. A manifest with `eraseHistory` is rejected as an unknown property (`JSON_INVALID`, exit code 3) and nothing is written. Warning `PRJ041` is retired.
- **Trends that record nothing:** a `run` bit that stays 0 gives an empty trend. Give the operand `"powerUp": "2"` (SET at power-up), or set the bit in the ladder or on a screen. The bundled examples up to beta.16 did not set it and are corrected.
- `xref`, `graph` and `impact` report the trend bit with the role `run` and the access `read` (before: `eraseHistory`, `write`), because the trend reads the bit.

### Added

- `PRJ139` (warning) in `verify project`: nothing in the project sets the `run` bit of a trend.
- This changelog.

## 2.0.0-beta.16

- `diff --ref <branch|tag|commit>` compares a project, or all changed files of a repository, with a version stored in git. Codes `GIT001`-`GIT007`.
- `textconv <file>` prints a project as stable text, so `git diff` and `git log -p` can show changes of `.vlp`, `.vlx` and `.vld` files.
- `graph` returns the dependency graph around operands, subroutines or screens as JSON, Mermaid or DOT. Codes `GRF001`-`GRF004`.
- `impact` lists what the differences between two projects reach: operands, screens and physical outputs, with a risk level. Codes `IMP001`-`IMP009`.
- Fix: `inspect` no longer reports `INS006` for keypad entry fields.

## 2.0.0-beta.15

- Interface in English, German and Polish (`--lang`, `VLGEN_LANG`, system language). Scripts should read codes and JSON keys, not message texts.
- `project` writes Data Tables with their values directly into the `.vlp` file (`PRJ044`-`PRJ046`). `PRJ040` now means that the tables were written, not exported as XML.
- New HMI screens for monochrome panels: V130, V120, V230, V260, V280, V290 and V530.
- `examples/PRZYKLADY.md` was replaced by `examples/EXAMPLES.md`.
- Fix: `dryRun` is reported correctly in the envelope of failed commands.

## 2.0.0-beta.14

- `inspect --display` (element details of selected screens), `xref` (every use of an operand, `XRF001`-`XRF005`) and `diff --base` (differences between two projects).
- Rung fingerprints in `inspect --section ladder` and the guard `rungExpect` (`PRJ043`).
- `displays.operations`: edits of existing screens (`PRJ071`-`PRJ080`).
- `move` with `toSubroutine`: a rung moved to another subroutine (`PRJ059`).
- HMI layout checks in `verify project` (`PRJ133`-`PRJ137`).

## 2.0.0-beta.13

- **Compare elements (breaking fix):** gt, ge, ne, le and lt now write the correct VisiLogic codes. Up to beta.12 only `eq` was correct, and wrong rungs pass Build All, so review compare rungs in projects generated with beta.12 or earlier.
- `binarytext` fields are written like in VisiLogic; `color` and `background` are an error there, use the state colors.
- Safer input handling: no network or device paths in manifests, limits for archives and model packs. `VLD004` is now an error.

## 2.0.0-beta.12

- Hardware configuration: catalog (`hardware list`, `hardware show`), `inspect --section hardware`, the manifest section `hardware` and `project --new <model> --io <configuration>` (`PRJ060`-`PRJ070`, `PRJ127`-`PRJ132`).
- Ladder, subroutines and operands for V130 and the legacy models; features that the project database cannot store are refused (`PRJ036`, `PRJ042`).

## 2.0.0-beta.11

- `project --new <model>` creates projects from scratch with 18 bundled model packs; `model import` and `model list`.
- Native VisiLogic rung geometry; layouts of earlier versions are reported with `VLX038`.
- `--template` mode takes over the empty startup screen of the template.

## 2.0.0-beta.10

- First public version of the .NET 10 command-line tool. It replaces the PowerShell generators (`v1.0.0`, branch `legacy`).
