# Security policy

Do not report vulnerabilities through public issues.

Send a vulnerability report through the contact available on the repository owner's profile, or use GitHub **Private vulnerability reporting** when it is available.

A report should contain:

- the version or commit,
- steps to reproduce,
- the impact of the vulnerability,
- the expected and actual behavior,
- technical data or proof, without sharing confidential real customer data.

Do not put passwords, confidential database files or VisiLogic project data in a report. You may share an anonymized minimal example.

## Threat model and deliberate decisions

- **Input files are untrusted.** `.vlp`/`.vld` archives have limits on the number of entries and the unpacked size, model packs have a limit on the unpacked JSON size, and the `file` fields of the manifest reject network paths (`\\host\share`, `//host`) and device paths (`\\?\`, `\\.\`, `CON`, `NUL`, `COM1`…). Temporary files used for writing have random names and are created only as new files.
- **The operand CSV is not a spreadsheet (CWE-1236, decision “won't fix”).** The file produced by `vlgen operands` is a VisiLogic import format: the columns, separator and description text must stay as VisiLogic writes and reads them. Prefixing descriptions that start with `=`, `+`, `-` or `@` with an apostrophe or a space would change the operand descriptions after import into the controller. Do not open this file in Excel or another spreadsheet; use a text editor or `vlgen inspect` to review it.
