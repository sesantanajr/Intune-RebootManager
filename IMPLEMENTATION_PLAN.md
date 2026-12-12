# Implementation plan

Version 1.0.0. Status of each phase is tracked in [TASKS.md](TASKS.md); evidence is in [VALIDATION.md](VALIDATION.md).

| Phase | Scope | Main deliverables |
|---|---|---|
| 1. Research | Windows APIs, Intune limits, Fast Startup, toast registration | [docs/REFERENCES.md](docs/REFERENCES.md) |
| 2. Architecture | Service + per-session agent, IPC, state, boot validation, effective mode | [ARCHITECTURE.md](ARCHITECTURE.md) |
| 3. Policy catalog | 101 policies, one source of truth, generator | `tools/policy_catalog.py`, `tools/generate.py`, `policies/` |
| 4. Core engine | State machine, calculators, boot tracker, state store, validation, simulator | `src/RebootManager.Core` |
| 5. IPC | Contracts, framing, ACL, identity, rate limit | `src/RebootManager.IPC` |
| 6. Service | Windows service, Windows platform adapters, restart executor, status | `src/RebootManager.Service` |
| 7. User interface | WPF agent, toasts, accessibility, branding, localization, preview mode | `src/RebootManager.UI` |
| 8. Diagnostics | CLI: status, validate, simulate, preview, profiles | `src/RebootManager.Diagnostics` |
| 9. Scripts | Install, uninstall, detect, repair, tools, Remediations, Custom Compliance | `scripts/` |
| 10. Build and package | Self-contained publish, Intune package folder, manifest with SHA-256 | `build/` |
| 11. Tests | xUnit, Pester (static and functional), ADMX validation, E2E on CI runner | `tests/` |
| 12. CI/CD | Least-privilege workflows, manual draft release | `.github/` |
| 13. Visual identity | Icon, banner, social preview, real UI previews | `assets/branding`, `docs/images/ui` |
| 14. Documentation | README (EN, pt-BR), security, limitations, wiki (41 + 41 pages, including the Intune step-by-step guide) | root docs, `docs/`, `wiki/` |
| 15. Final audit | Consistency, honesty of claims, validation statuses | [VALIDATION.md](VALIDATION.md) |

## Principles

* Safe defaults: a fresh install only audits; automatic restart needs three explicit settings.
* All decisions in the service; the user agent only displays and forwards choices.
* One policy catalog drives ADMX, ADML, code, docs and traceability.
* No real restart during development or tests; simulator and virtual clock instead.
* Claims in documents match evidence: static checks are never reported as functional Windows tests.
