# Tasks

Legend: `[x]` done, `[ ]` open, `[-]` out of scope for 1.0.0.

## 1.0.0

- [x] Research Windows APIs and Intune limits (docs/REFERENCES.md)
- [x] Architecture and threat model (ARCHITECTURE.md, SECURITY.md)
- [x] Policy catalog, ADMX/ADML en-US and pt-BR, generator with `--check`, traceability matrix
- [x] Core engine: 12 states, snooze strategies, deadline floors, exceptions budget, maintenance calendar, reboot-loop protection
- [x] Boot tracker: monotonic clocks, events 1074/6008/Kernel-Boot 27, Fast Startup handling
- [x] Atomic state store with checksum, backup and recovery
- [x] IPC: ACL, FirstPipeInstance, identity from handle, closed commands, rate limit
- [x] Windows service: session-aware, agent launch per session, restart executor, status publisher, Event Log
- [x] WPF agent: toast, dialog, tray, accessibility, themes, DPI, multi-monitor, localization, preview mode
- [x] Branding: local/UNC/https allow-list, SHA-256, protected cache, 15 message variables
- [x] Diagnostics CLI (no restart capability)
- [x] Scripts: Install, Uninstall, Detect, Repair, Get-Status, Get-Configuration, Test-Configuration, Export-Diagnostics, Reset-State
- [x] Remediations (health, reboot compliance) and Custom Compliance (discovery + JSON)
- [x] Build.ps1 and Build-IntunePackage.ps1 (no `.intunewin` generated without the Microsoft tool)
- [x] Seven reference profiles (JSON and REG)
- [x] xUnit, Pester static/functional, ADMX validation, E2E on CI runner
- [x] CI workflow and manual draft release workflow
- [x] Icon, hero banner, social preview
- [x] README EN and pt-BR, SECURITY, KNOWN_LIMITATIONS, CHANGELOG, CONTRIBUTING, LICENSE
- [x] Wiki 41 EN + 41 pt-BR pages (incl. Intune step by step with screenshots), sidebar, footer, publish script (`tools/publish-wiki.sh`, dry run by default)
- [ ] Manual test on a Windows 10 22H2 and a Windows 11 VM with a real restart (see VALIDATION.md, NOT TESTED items)
- [ ] Pilot in a real Intune tenant: ADMX import, Win32 app, Remediations, Custom Compliance
- [ ] Screen reader pass (Narrator, NVDA) on a real session
- [ ] Code signing by the publishing organization
- [ ] Publish the wiki and set the social preview image in the repository settings (owner action)
- [ ] First release (manual approval in the `release` environment)

## Later

- [-] ARM64 hardware validation
- [-] Windows Server support
- [-] Additional languages
