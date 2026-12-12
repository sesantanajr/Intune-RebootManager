# Security

Português (Brasil): [ver abaixo](#segurança-pt-br).

## Reporting a vulnerability

Report vulnerabilities privately through
[GitHub Security Advisories](https://github.com/sesantanajr/Intune-RebootManager/security/advisories/new). Do not open public
issues for security problems. Include the version, the Windows build, the steps and the impact. You will receive an
acknowledgement within 7 days. Supported versions: the latest release.

## Security model

Reboot Manager runs a LocalSystem service that can restart the computer. The design goal is that **nobody except the policy
owner (Intune or Group Policy administrator) can make it restart a device**, and that no user can use it to run code or read
data they could not read before.

### Assets

* The ability to restart the device (availability, possible data loss).
* The cycle state and logs (integrity of compliance reporting).
* The service's LocalSystem privileges.

### Trust boundaries

| Boundary | Control |
|---|---|
| Policy source (HKLM\SOFTWARE\Policies) | Writable only by administrators/SYSTEM. Values are typed, range-checked and validated; an invalid policy never restarts the device. |
| Named pipe (user session to service) | ACL (SYSTEM full; Administrators and Authenticated Users read/write without CreateNewInstance; NETWORK denied), FirstPipeInstance, 64 KB messages, 10 s timeouts, closed command enum, server-side validation, caller identity from the pipe handle, per-process rate limit. |
| Service to user session | The agent is started with the user's own token (WTSQueryUserToken + CreateProcessAsUser), never elevated; the service never shows UI. |
| Branding files | Local, UNC or https only, allow-listed hosts, no credentials in URLs, no redirects off the allow-list, 2 MB / 4096 px limit, PNG/JPEG/ICO header validation, optional SHA-256 pinning, copied to a protected cache; remote download is off by default. |
| Data folder | `C:\ProgramData\Jornada365\RebootManager`: inheritance removed; SYSTEM and Administrators full control; Users read on Assets and Cache only. State, logs and diagnostics are not readable by standard users. |
| Binaries | `C:\Program Files\Jornada365\RebootManager` (administrator-only write). Install verifies SHA-256 of every package file against `manifest.json`. |

### Threats and mitigations (STRIDE)

| Threat | Example | Mitigation |
|---|---|---|
| Spoofing | A process impersonates the service pipe | `FirstPipeInstance`; clients refuse a server outside session 0. |
| Spoofing | A user claims another identity in a message | Identity comes only from the pipe handle and impersonation. |
| Tampering | A user edits the state to reset the cycle | State folder not writable by users; checksum; corrupt state starts a new cycle with grace, it never shortens it. |
| Tampering | A user replaces a branding image with a malicious file | Images are copied by the service after validation; only the validated copy is used; users cannot write the cache. |
| Tampering | Path traversal or reparse points | Paths are validated (no `..`, ADS, device paths); reparse points are refused for state and cache. |
| Repudiation | "I never got a warning" | Every notification shown, failed, closed or ignored is logged with user and channel; Event Log entries. |
| Information disclosure | Logs or diagnostics leak personal data | Logs avoid content; diagnostics ZIP is anonymized by default (computer, domain, user names, e-mail, IPv4, SIDs). No meeting content, window titles, audio or video is read. No telemetry. |
| Denial of service | Flooding the pipe | Rate limit per process, 64 concurrent connections, size and time limits. |
| Denial of service | Reboot loop | Six automatic restarts in 24 h or two early restarts in a row block automatic restarts for 24 h; retry limit and cooldown. |
| Denial of service | Unexpected restart after a bad policy | Invalid policy keeps the last-known-good and disables automatic restart; three-key interlock; policy re-read right before restarting. |
| Elevation of privilege | Using the service to run code | No command accepts a path, command line or script. The service never downloads or executes code. |
| Elevation of privilege | DLL planting in the install folder | Install folder under Program Files (administrator-only write); self-contained publish. |

### Out of scope

* Local administrators: they can stop or remove the service. The product is **not** tamper-proof against administrators and
  does not claim to be.
* Physical access, kernel attacks, a compromised Intune tenant or GPO.

### What the product never does

* No Microsoft Defender exclusions, no antivirus changes, no UAC changes, no global execution policy changes.
* No AppLocker or WDAC bypass, no hiding, no persistence outside the documented service, folders and shortcut.
* No download and execution of code, no stored credentials, no external telemetry.
* It never disables Fast Startup or Windows Update and never cancels Windows Update, Intune or Configuration Manager restarts.

### Repository hygiene

No certificates, private keys, tokens or secrets are stored in the repository. Microsoft tools (IntuneWinAppUtil.exe) are not
redistributed. CI checks that no `.intunewin`, `.pfx`, `.p12`, `.key` or `.snk` file is committed. Code signing, when used, is
done by the publishing organization with its own certificate outside this repository.

## Segurança (pt-BR)

### Relatar uma vulnerabilidade

Relate de forma privada pelo [GitHub Security Advisories](https://github.com/sesantanajr/Intune-RebootManager/security/advisories/new).
Não abra issue pública. Informe versão, build do Windows, passos e impacto. Resposta em até 7 dias.

### Resumo do modelo

* Somente o dono da política (administrador do Intune ou do GPO) pode fazer o produto reiniciar um dispositivo.
* O pipe nomeado aceita apenas um conjunto fechado de comandos, valida tudo no serviço e identifica o chamador pelo handle.
* O agente roda com o token do próprio usuário, nunca elevado; o serviço nunca mostra interface.
* Política inválida nunca reinicia: a última política válida é mantida e a reinicialização automática fica desligada.
* Proteção contra loop de reinicialização, limite de tentativas e releitura da política antes de reiniciar.
* Diagnósticos anonimizados por padrão; nenhum conteúdo de reunião, janela, áudio ou vídeo é lido; sem telemetria.
* **Não é inviolável para administradores locais.**
* Nunca cria exclusões no Defender, nunca altera UAC ou política de execução, nunca baixa nem executa código, nunca desativa o
  Fast Startup ou o Windows Update e nunca cancela reinicializações do Windows Update, Intune ou Configuration Manager.
