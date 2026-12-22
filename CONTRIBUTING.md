# Contributing to vlgen

## Requirements

- Windows x86
- Visual Studio 2026 or the .NET 10 SDK
- Microsoft Jet OLEDB 4.0 for tests that integrate real VisiLogic files

## Setup

```powershell
dotnet restore
dotnet build
dotnet test
```

Send code changes to the `test` branch; the `main` branch is reserved for accepted released versions.

## Rules

- Do not commit `.vlp` files, databases, secrets or data taken from real projects.
- Do not commit `appsettings.Local.json`, generator output or the `bin`, `obj` and `publish` directories.
- Add xUnit tests for logic changes.
- Keep error codes and JSON formats consistent with the existing patterns.
- Check the result in VisiLogic and run **Build All** before distributing generated projects.
- Do not change the central package versions without a separate justification and a dependency check.

Before sending a pull request, run `dotnet build` and `dotnet test`, then describe the scope of the changes, the impact on input formats and how you verified them.
