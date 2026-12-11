# Robustness checks

The rules these checks protect are in [src/Obfuscar/DESIGN.md](../src/Obfuscar/DESIGN.md).

Checks that obfuscated assemblies still run. CI runs the samples; the corpus is a local tool to find new
defects. No assemblies are committed: a defect found in a third-party assembly is reduced to the smallest
source which triggers it. The runner builds the Global Tool from the `ThirdParty/Metadata` submodule.

## Samples

```bash
dotnet run --project robustness/Runner -- samples
```

- `Samples/SelfCheck`: a library and an app, obfuscated together under several settings.
- `Samples/Regressions`: one minimal reproduction per known defect.
- `Samples/NetStandard`: defects that need a netstandard2.0 input.

Each program prints `FAIL <name>: <reason>` for a broken check. The exit code is 0 only if all runs pass.

## Corpus

```bash
dotnet run --project robustness/Runner -- corpus <directory>
```

Obfuscates every DLL of the directory on its own, with `KeepPublicApi=false`, and verifies that types,
signatures, attributes and non-generic method bodies still resolve. Use a flat directory of assemblies
with their dependencies, for example copies from the NuGet cache. Never commit these assemblies.

A `broken` result is a candidate, not a confirmed defect: a missing dependency or a mismatching reference
assembly can also cause it. Reduce it to a case in `Samples/Regressions` before fixing it. The corpus
mode needs the netstandard.library 2.0.3 package in the NuGet cache; running the samples first restores it.

## Pinned packages

```bash
dotnet run --project robustness/Runner -- packages
```

Downloads the packages listed in `Pinned` (`Runner/Program.cs`) from nuget.org, runs the corpus check on their
libraries, and runs in CI. Use it for a defect that only a large real assembly triggers and that could not be
reduced to a source sample. Give each entry the reason, and confirm that the check fails without the fix.

Public API check of the samples (`KeepPublicApi=true`): `dotnet run --project robustness/Runner -- publicapi samples`.
For a directory of assemblies: `publicapi <directory>`.
