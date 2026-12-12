Intune Reboot Manager enforces a maximum uptime on Windows 10/11 devices managed by Microsoft Intune or Group Policy, with
progressive reminders, user snoozes, a final countdown and an automatic restart at the deadline. A new installation only
audits: automatic restarts need three explicit settings.

**Deployment guide with screenshots:** [English](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/DEPLOYMENT-GUIDE.md) ·
[Português (Brasil)](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/GUIA-DE-IMPLANTACAO.md)

## What to download

| File | What it is |
|---|---|
| `…-x64-Intel-AMD.intunewin` | Win32 app for **Intel and AMD** devices (x64, also called amd64): almost every PC |
| `…-ARM64.intunewin` | Win32 app for **Arm** devices (Snapdragon) |
| `…-Intune-files.zip` | Everything else, the same for both: ADMX/ADML, detection script, custom compliance and remediations, in folders, with a `README.txt` |
| `SHA256SUMS.txt` | SHA-256 of the files above |

Most organizations need **one `.intunewin` and the zip**. The `.intunewin` files were created in GitHub Actions with the
Microsoft Win32 Content Prep Tool, downloaded from Microsoft's repository during the build and checked for a valid
Microsoft signature. The tool is not part of this repository. The binaries are not code-signed.

## O que baixar

Para quase todos os PCs (Intel ou AMD), baixe o `…-x64-Intel-AMD.intunewin`; para dispositivos Arm (Snapdragon), o
`…-ARM64.intunewin`. Baixe também o `…-Intune-files.zip`, com o ADMX/ADML e os scripts do Intune. O passo a passo com
capturas de tela está no [guia de implantação](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/GUIA-DE-IMPLANTACAO.md).

## What was tested

See [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md). In short: 127 unit
tests, 92 Pester tests and a 14-step install/repair/uninstall end-to-end run on Windows Server 2025 (CI); ADMX import,
custom compliance and the Win32 app upload in a real Intune tenant. **Not tested:** a Windows 10/11 client with a
signed-in user (toasts and dialog in a real session), installation through Intune on a device and a real automatic
restart. Start with a pilot group in audit mode.

Full list of changes: [CHANGELOG.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md) ·
Known limitations: [KNOWN_LIMITATIONS.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/KNOWN_LIMITATIONS.md)
