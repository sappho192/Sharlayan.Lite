# Repository guidance

This file applies to the whole Sharlayan.Lite repository.

## Repository identity

- This checkout is the fork `sappho192/Sharlayan.Lite`.
- `origin` is `sappho192/Sharlayan.Lite`; `upstream` is `FFXIVAPP/sharlayan`.
- The default and release branch is `min-chat`, not upstream's `main`.
- Always pass `--repo sappho192/Sharlayan.Lite` to `gh`. Repository auto-detection may resolve to
  upstream and show or dispatch the wrong workflow.
- Keep commits scoped and stage explicit paths. Preserve unrelated user changes and untracked files.

## Package contract

- Inspect `Sharlayan/Sharlayan.csproj` for the current `<Version>`, `<FileVersion>`, and target
  frameworks (`net462;net48;net6.0;net7.0;net8.0;net10.0`) rather than relying on hardcoded
  version numbers in documentation.
- `AssemblyVersion` remains `8.0.0.0` for binary compatibility.
- Packages include an embedded `README.md` and `.snupkg` symbols.
- Inspect `Sharlayan/Resources/HermesV2/embedded.json` (and compute its SHA-256) for the current
  embedded Hermes v2 fallback revision. Embedded bytes must match an immutable Hermes v2 production
  manifest byte-for-byte (UTF-8 without BOM, LF-only); never embed a candidate.

## Hermes v2 invariants

- Resource priority is remote → valid cache → embedded. Remote failure must fall back cleanly to
  cache/embedded rather than fail handler construction.
- Validate schema, compatibility, revision hash, publication status, and every required layout
  before applying a manifest.
- `chatLog`, `talk` (`LastTalk`), `currentTalk`, and `battleTalk` (when present in the manifest)
  must come from the same manifest revision and be applied atomically. Never mix remote signatures
  with embedded structures.
- Freeze the selected revision for a handler lifetime. Do not hot-swap part of a running handler.
- Remote and cache manifests may be `generated` or `live-verified`. A `generated` manifest is
  accepted only when its compatibility floor is Sharlayan.Lite `9.2.1` or newer and it contains no
  live-verification metadata.

## Dialogue semantics

- `LastTalk` is the last committed standard Talk value, not proof that the Talk addon is currently
  visible.
- `LastTalk` UTF-8 length is `BufUsed - 1`; `StringLength(+0x18)` may be zero for valid live values.
  Validate pointer, bounded size, null terminator, strict UTF-8, and a stable before/after snapshot.
- `CurrentTalk` comes from the visible, ready `Talk` addon (`AtkValues[0]` text, `AtkValues[1]`
  speaker, `ManagedString(0x28)` values).
- `GetTalk()` is current-first and falls back to `LastTalk` only when `CurrentTalk` is absent or
  temporarily unavailable.
- `BattleTalk` comes from the visible, ready `_BattleTalk` addon verified via stable multi-read
  snapshots.
- Shared logs must omit actual speaker names and dialogue text by default. Use `--print-talk` only
  with explicit permission in a local diagnostic session.

## Build and validation

Run:

```powershell
dotnet run --project tools/Sharlayan.ChatResources.Generator/Sharlayan.ChatResources.Generator.csproj --configuration Release --no-launch-profile
git diff --exit-code -- Sharlayan/Resources/GeneratedChatResources.g.cs
dotnet restore Sharlayan.sln
dotnet build Sharlayan.sln --configuration Release --no-restore --nologo
dotnet test Sharlayan.Tests/Sharlayan.Tests.csproj --configuration Release --no-build --no-restore --nologo
dotnet pack Sharlayan/Sharlayan.csproj --configuration Release --no-build --no-restore --nologo --output artifacts/packages -p:PackageVersion=<version>
.\tools\Verify-Package.ps1 -PackageDirectory .\artifacts\packages -ExpectedPackageVersion <version> -ExpectedRepositoryCommit <final-verifier-sha>
.\tools\Verify-PackageConsumer.ps1 -PackageDirectory .\artifacts\packages -ExpectedPackageVersion <version> -ExpectedRepositoryCommit <final-verifier-sha>
```

Live smoke is manual because it requires an interactive game session and a GPU-capable Windows
instance. Build and unit tests are not substitutes for live attach, Talk/BattleTalk reading,
CHATLOG polling, or cursor-wrap evidence. Never carry a version-scoped live-smoke waiver from a
prior release into a new release.

## NuGet release and privacy

- Workflow: `.github/workflows/release.yml` on branch `min-chat`.
- First dispatch with `publish=false`; inspect build, tests, package verification, and artifact.
- Then dispatch the same version with `publish=true` (protected `production` environment, GitHub
  OIDC via `NuGet/login`; do not introduce a long-lived stored API key, and grant `id-token: write`
  only to the publish job).
- NuGet versions are immutable: confirm the target version does not exist on NuGet before
  publishing, never rerun an already-published version, and never use `--skip-duplicate`. Push
  `.nupkg` with `--no-symbols` and submit the verified `.snupkg` separately once.
- After publication, wait for NuGet flat-container and registration indexing, then verify restore
  and build from a clean consumer NuGet cache.
- Do not copy environment identifiers, reviewer identities, local user paths, process IDs, player
  names, user-generated chat, NPC names, or raw NPC dialogue into public documentation. Retain only
  match status, source, visibility, and lengths in committed artifacts, and never print secret
  values when inspecting GitHub configuration metadata.
