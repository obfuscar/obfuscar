# AGENTS.md

## Unit tests

Tests live in `src/Tests` (`ObfuscarTests.csproj`) and run on xUnit v3 with Microsoft.Testing.Platform.

### New test files must be added to the csproj

`ObfuscarTests.csproj` lists test sources with explicit `<Compile Include="..." />` entries
(it does not glob). A new `*Tests.cs` file that is not listed is silently ignored: the build
succeeds, but the test is missing from the DLL and any filter reports `Zero tests ran`
(exit code 8). When adding a test:

1. Add `<Compile Include="MyNewTests.cs" />` to `src/Tests/ObfuscarTests.csproj`.
2. Test input sources in `src/Tests/Input/` are compiled at test time by `TestHelper.BuildAssembly`
   (Roslyn), so they do not need csproj entries. They can only use references that
   `TestHelper` supplies (for example, `System.Linq` is not available).
3. Rebuild, then confirm the test shows up in the run (`total: 1`, not `Zero tests ran`).

### Running tests

```bash
dotnet test --project src/Tests/ObfuscarTests.csproj -f net10.0 \
  --filter-query "/*/*/CollectionExpressionTests/*"
```

- The classic `--filter` does not work; use `--filter-query` with `/*/*/Class/Method*`.
- Wildcards are only allowed at the start or end of each arm.
- Always check the `total:` / `succeeded:` summary lines. A filter that matches nothing still
  runs without a test failure message.

## Releasing

Two packages are released from two repositories, always in this order:

1. `LeXtudio.Metadata.Mutable`, from the submodule `ThirdParty/Metadata` (`lextudio/AssemblyTools`), when it has changes.
2. `Obfuscar` and `Obfuscar.GlobalTool`, from this repository. The metadata library ships inside them.

### Rules

- **Tag first, then build.** GitVersion takes the version of every package from the git tag; `pre.build.ps1` also
  generates `Obfuscar.nuspec` from it. A package built before the tag exists has the wrong version: discard it.
- The tag is annotated, named `vX.Y.Z`, and points to a reviewed commit that is already on `origin/master`. Push the
  tag before building. Build from a clean checkout of exactly that commit, on the branch `master`.
- Never move or reuse a pushed tag, and never replace a version on nuget.org. A mistake gets a new version.
- The maintainer confirms the version number before tagging.
- Sign only on the maintainer's Windows machine, where they enter the PIN. Unsigned packages, such as those built
  on macOS, are for tests only.
- Signing, and pushing to nuget.org, each need the maintainer's own yes in the session that does it. A yes relayed by
  another session does not count.
- `pack.all.bat` signs as well, in both repositories. It only packs when `CI=true` is set, so set that until signing is
  approved.
- Do not use `dist.all.bat publish` of the metadata library: it pushes without stopping for the checks below.

### Steps

1. Metadata library: commit, review, push, tag, build, check, sign, push the package.
2. Here, in one commit: move the `ThirdParty/Metadata` pointer to the tagged commit and set the same version in
   `src/Directory.Packages.props`. Run the tests against the package, not with `UseNuGetPackages=false`.
3. Push `master`, tag, then `dist.all.bat` on Windows (it builds, packs and signs), check, and push the packages.
4. Publish the GitHub release from the tag, then answer the issues it fixes.

nuget.org needs time to index a new metadata package. To go on without waiting, put the **signed** `.nupkg` into
`ThirdParty/Metadata/artifacts/nuget`; restore finds it there. CI cannot, so rerun it after the package is indexed.

### Checks before pushing to nuget.org

- Every package has the version of the tag, without a prerelease suffix, and no file of an older version is in the folder.
- The commit recorded in the package or its assemblies is the tagged commit.
- `dotnet nuget verify --all` passes for every package.
- `Obfuscar.Console.exe` inside the `Obfuscar` package has a valid Authenticode signature (3.0.4 and 3.0.5 shipped
  without one).
- The `LeXtudio.Metadata.Mutable.dll` inside the Obfuscar packages has the expected version.
- All tests pass on Windows, or the maintainer has accepted each known failure.
