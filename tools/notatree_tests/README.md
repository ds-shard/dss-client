# notatree_tests

Checks for notatree's own code in `godot/GUO/src/Notatree/` that run without the engine.
`scripts/check.sh` runs them, and so does the `notatree` CI job.

```
dotnet run --project tools/notatree_tests/NotatreeTests.csproj -c Release
```

The project links the production files it checks, in the style of GUO's own
`tools/*_tests`. `Stubs/` holds test-only stand-ins for GUO files that would pull in the
engine. The program exits non-zero on the first failed check.
