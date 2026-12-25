# Tasks

Legend: `[x]` done, `[ ]` open.

## Open

- [ ] Pilot of 2.0.0 on devices: delivery of policy and app by Intune (new, and as an upgrade of 1.0.0), remediations, custom compliance
- [ ] Windows 10 and Windows 11 x64 clients with a signed-in user
- [ ] One complete round on one computer: automatic restart, start of Windows, confirmation of the restart
- [ ] Screen reader pass (Narrator, NVDA)
- [ ] Code signing certificate for the project
- [ ] New portal pictures for the deployment guide with version 2.0

## 2.0.0

- [x] Review of the whole solution, with every finding in [CHANGELOG.md](CHANGELOG.md)
- [x] Runtime decision, Rust included ([ADR 0001](docs/adr/0001-runtime.md)); move to the .NET Framework of Windows
- [x] Restart that Windows accepts while users are signed in, proven on disposable computers
- [x] Boot detection from numbers instead of localized text
- [x] Service: evaluation repeated after errors, own recovery, policy read at every evaluation
- [x] Window and notifications: focus, first notification, outdated notifications, texts, small screens, cancelled schedule
- [x] ADMX/ADML: namespace with version, reviewed texts, `ReopenAppsAfterRestart`, contract of the 1.0 values
- [x] Transactional installer with rollback, health check, exit codes for Intune, entry in Settings > Apps ([ADR 0002](docs/adr/0002-installer.md))
- [x] Intune scripts that ask the service, in 32-bit and 64-bit PowerShell
- [x] One package for x64 and ARM64, `.intunewin` in the build, checksums, attestation, optional signing
- [x] End-to-end tests on Windows Server 2022, Windows Server 2025 and Windows 11 for ARM64
- [x] README, guides and wiki in English and Portuguese (Brazil)
- [x] Templates, profile and app of the release created in an Intune tenant and assigned to a group of devices

## 1.0.0

- [x] Service, agent, diagnostics tool, IPC, state store, boot tracker, simulator
- [x] Policy catalog, ADMX/ADML in English and Portuguese, seven reference profiles
- [x] Installer, support scripts, remediations, custom compliance
- [x] Unit tests, script tests, workflows, documentation, wiki with 41 pages in each language

## Not planned

- Windows Server as a target, 32-bit Windows, Windows 10 on ARM64
