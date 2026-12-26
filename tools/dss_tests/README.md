# dss_tests

Checks for the project's own code in `godot/GUO/src/Dss/` that run without the engine.
`scripts/check.sh` runs them, and so does the `dss` CI job.

```
dotnet run --project tools/dss_tests/DssTests.csproj -c Release
```

The panel's pages (`godot/GUO/src/Dss/Ui/`) need no line in the project file or in `Program.cs`: a
production file named `...Model.cs` is linked by itself, and so are its checks in `Ui/<Name>Tests.cs`,
a class in the namespace `DssTests.Ui` with a `static void Run(Action<bool, string> check)`.

The project links the production files it checks, in the style of GUO's own
`tools/*_tests`. `Stubs/` holds test-only stand-ins for GUO files that would pull in the
engine. The program exits non-zero on the first failed check.
