# Implementation plan

What the solution is made of and where each part lives. Open work is in [TASKS.md](TASKS.md), evidence in [VALIDATION.md](VALIDATION.md).

| Part | Scope | Main deliverables |
|---|---|---|
| Research | Windows APIs, Intune limits, Fast Startup, notifications, runtime | [docs/REFERENCES.md](docs/REFERENCES.md), [docs/adr](docs/adr) |
| Architecture | Service + agent per session, IPC, state, boot validation, effective mode, restart plan | [ARCHITECTURE.md](ARCHITECTURE.md) |
| Policy catalog | 102 policies, one source of truth, generator | `tools/policy_catalog.py`, `tools/generate.py`, `policies/` |
| Core engine | State machine, calculators, boot evidence, state store, validation, simulator | `src/RebootManager.Core` |
| IPC | Contracts, framing, ACL, identity, rate limit | `src/RebootManager.IPC` |
| Service | Windows service, Windows adapters, restart executor, status | `src/RebootManager.Service` |
| User interface | WPF agent, notifications, accessibility, branding, localization, preview | `src/RebootManager.UI` |
| Diagnostics | Command line: status, validate, simulate, preview, profiles | `src/RebootManager.Diagnostics` |
| Scripts | Install, uninstall, repair, detect, support tools, remediations, custom compliance | `scripts/` |
| Build and package | Programs, Intune package, manifest with SHA-256, `.intunewin`, checksums, optional signing | `build/` |
| Tests | xUnit, Pester, PSScriptAnalyzer, ADMX contract, end-to-end on three versions of Windows | `tests/` |
| Automation | Tests for every push, release with attestation from a tag | `.github/` |
| Documentation | README, guides and wiki in English and Portuguese (Brazil) | root documents, `docs/`, `wiki/` |

## Principles

* Safe defaults: a new installation only observes; an automatic restart needs three explicit settings.
* All decisions in the service; the agent only displays and forwards choices.
* One policy catalog drives ADMX, ADML, code, documents and traceability. Existing policy values never change their meaning.
* A failed update leaves the device as it was.
* No real restart on a computer that somebody uses: simulator, virtual clock and disposable machines instead.
* Documents say what was tested, where, and what was not.
