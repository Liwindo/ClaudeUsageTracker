# Workflows

| Workflow | Purpose |
| --- | --- |
| `ci.yml` | Python variant: lock check, dependency validation, locale, emoji and docs checks, byte-compile, tests; on Dependabot PRs also a real EXE build; Dependabot automerge |
| `ci-csharp.yml` | C# variant: xunit tests, locale and docs checks; Dependabot automerge |
| `release.yml` | Version bump, CHANGELOG stamp, tag, tests, builds of both variants, .NET runtime check of the portable EXE, draft release |
| `release-integrity.yml` | Re-verifies the signed update manifest on publish and daily |
| `shipped-dependencies.yml` | Files what the published EXE ships as the dependency-graph snapshot |
| `python-pin-watch.yml` | Goes red when a newer CPython patch of the pinned version exists |

Signing and publishing a release stay local; see the C# README, "Secure in-app updates & release signing".
