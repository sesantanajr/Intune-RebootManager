# 2. Install with verified PowerShell scripts, as one transaction

* Status: accepted, 2026-12-24, for version 2.0.0

Resumo em português no [fim da página](#resumo-pt-br).

## Context

The product is delivered as an Intune Win32 app. The installer runs as SYSTEM without anybody watching, on devices in any state:
the reminder window may be open, a support tool may have a file in use, the disk may be full, a previous version may be broken.
The installer of version 1.0.0 copied over the installed files and had no way back when a step failed.

## Options

| Option | For | Against |
|---|---|---|
| **A. PowerShell scripts that work as a transaction** | No build tool, readable by the administrators who deploy them, the same functions repair the product and check its health | Needs `powershell.exe` to be allowed for SYSTEM; the rollback has to be written and tested here |
| B. MSI (WiX) | Rollback of files and services by Windows Installer, entry in the list of apps, known to every deployment tool | Checks of the data folder, health check after the start, recovery actions and taking over an installation of 1.0.0 would need custom actions, the part of an MSI that is hardest to get right. The Win32 app would still be needed for the detection |
| C. `setup.exe` | One file | The same logic again in another language, one more unsigned program for antivirus products to judge |

## Decision

Option A, with the rules of a transaction:

1. **Check first, change nothing.** Rights, another setup in progress, every file of the package against its SHA-256, version of
   Windows and of the .NET Framework, free space, no newer version installed.
2. **Prepare next to the product.** The new version is copied to a folder of its own while the old one keeps running.
3. **Switch by renaming.** The old folder stays until the end.
4. **Prove that it works.** The service has to start, answer and finish one evaluation within 90 seconds.
5. **Otherwise go back.** The previous version is put back and started, and the exit code tells Intune what happened.

The exit codes say what to do next: `1618` asks Intune to try again (a file is in use), `1603` is a damaged package, `1633` a
device that is not supported, `1638` a newer version that is already installed.

`Install.ps1`, `Repair.ps1`, `Uninstall.ps1` and the health remediation use the same module, so there is one implementation of
"the service is registered correctly" and one of "the data folder can be trusted".

## Consequences

Good:

* An update that fails leaves the device with the version it had. The end-to-end tests do this on purpose: a file in use, a
  changed package, an older package and a new version whose service does not start.
* The product appears in the list of installed apps and can be removed there.

Bad, and accepted:

* **An `AllSigned` execution policy set by Group Policy or Intune wins over `-ExecutionPolicy Bypass`.** The scripts have to be
  signed then. `Build-IntunePackage.ps1 -SigningCertificateThumbprint` signs scripts and programs with your certificate.
* **App Control for Business (WDAC) and AppLocker** put PowerShell in Constrained Language Mode for scripts they do not trust,
  and the installer cannot work there. Sign the package and trust the certificate.
* **The attack surface reduction rule that blocks rare, new executables** (`01443614-cd74-433a-b99e-2ecdc07bfc25`) can block the
  unsigned programs of the product. Sign them, or add an exclusion for the installation folder.
* Without a signature, the origin of the files is proven by the attestation of the build and by `SHA256SUMS.txt`, not by Windows.

## When to look at this again

* The product is offered outside of Intune, where people expect an MSI.
* A code-signing certificate for the project becomes available.

## Resumo (pt-BR)

O instalador continua em PowerShell, mas agora trabalha como uma transação: verifica tudo antes de mudar qualquer coisa, prepara a
versão nova ao lado da antiga, troca as pastas, exige que o serviço inicie e responda, e volta para a versão anterior se algo
falhar. Um MSI precisaria de ações personalizadas justamente nas partes mais delicadas, e um `setup.exe` repetiria a mesma lógica
em outro programa sem assinatura.

Limites aceitos: com a política `AllSigned`, com o App Control for Business (WDAC) ou com o AppLocker, assine o pacote com o
certificado da sua organização (`Build-IntunePackage.ps1 -SigningCertificateThumbprint`). A regra de redução de superfície de
ataque que bloqueia executáveis raros também pode exigir assinatura ou uma exclusão.
