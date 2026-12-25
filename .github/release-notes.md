<!-- One line for each paragraph: in the text of a release GitHub shows every line break. -->

Intune Reboot Manager reminds people to restart Windows, lets them postpone it within your limits and, only if you enable it, restarts the computer at the deadline after a visible countdown. Managed by Microsoft Intune or Group Policy.

> [!IMPORTANT]
> **Upgrading from 1.0 with automatic restarts enabled?** Version 1.0 could not restart a computer while a user was signed in, unless apps were closed by force. Version 2.0 does restart it. Read the [upgrade notes](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md#read-before-you-upgrade) first.

## Download

| File | What it is |
|---|---|
| [Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin) | The app for Intune (Win32), for x64 and ARM64 |
| [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip) | ADMX/ADML templates, detection script, custom compliance, remediations |
| [Intune-RebootManager-2.0.0-Package.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Package.zip) | The same app as plain files: Configuration Manager, Group Policy, manual setup |
| [SHA256SUMS.txt](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/SHA256SUMS.txt) | Checksums |

For Intune you need the first two. **[Deployment guide, step by step](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/DEPLOYMENT-GUIDE.md)**

## Highlights

* 2 MB instead of 182 MB, with nothing to install besides the product; one package for x64 and ARM64.
* Restarts work while users are signed in, and the log says who asked Windows, how, and what Windows answered.
* The time on the screen is the time of the restart, with enough notice also after sleep, on weekends and after a new policy.
* If other software blocks the reminder window, Windows itself tells the user when the computer restarts.
* An installer that checks first and puts the previous version back when something fails, also after an interrupted setup.
* Reminders that do not take the keyboard away, disappear when they are out of date, and can cancel a scheduled restart.
* ADMX that can be imported next to the old one, with corrected help texts in English and Portuguese and one new setting.
* More than 40 corrections: [changelog](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md).

A new installation only observes. What was tested on which system, and what was not, is in [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md): start with a pilot group. The programs are not code-signed; `gh attestation verify <file> --repo sesantanajr/Intune-RebootManager` proves where the files come from.

---

## Em português

O Intune Reboot Manager lembra as pessoas de reiniciar o Windows, deixa adiar dentro dos seus limites e, somente se você habilitar, reinicia o computador no prazo final, depois de uma contagem regressiva visível.

**Vai atualizar da versão 1.0 com reinicialização automática habilitada?** A 1.0 não conseguia reiniciar um computador com usuário conectado, a menos que os aplicativos fossem fechados à força. A 2.0 reinicia de verdade. Leia antes o [guia de atualização](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/GUIA-DE-IMPLANTACAO.md#atualizar-da-versão-10).

Para o Intune, baixe o `.intunewin` (um só arquivo para x64 e ARM64) e o `Intune-files.zip` (modelos ADMX/ADML e scripts), e siga o **[guia de implantação passo a passo](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/GUIA-DE-IMPLANTACAO.md)**. O `Package.zip` é o mesmo aplicativo em arquivos comuns, para Configuration Manager, Group Policy ou instalação manual.
