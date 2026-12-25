Intune Reboot Manager - Intune files
====================================

The app itself is the .intunewin file of the release, the same for x64 and ARM64.
This zip has everything else the Intune admin center asks for.

Deployment guide with pictures:
  https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/DEPLOYMENT-GUIDE.md

Folder           File                               Where it goes in Intune
---------------  ---------------------------------  --------------------------------------------
ADMX             Intune-RebootManager.admx          Devices > Configuration > Import ADMX (step 1)
ADMX\en-US       Intune-RebootManager.adml          Same import: Intune accepts only the en-US ADML
ADMX\pt-BR       Intune-RebootManager.adml          Group Policy Central Store only (not Intune)
Win32-app        Detect.ps1                         Win32 app > Detection rules > custom script (step 3)
Compliance       Discovery-RebootCompliance.ps1     Compliance > Scripts (step 4, optional)
Compliance       RebootCompliance.json              Compliance policy > Custom compliance (step 4)
Remediations     Detect-/Remediate-RebootManagerHealth.ps1   Remediation: the service works (step 5, optional)
Remediations     Detect-/Remediate-RebootCompliance.ps1      Remediation: uptime reminder (step 5, optional)

Install command    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
Uninstall command  powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1

None of these scripts restarts the device.


Intune Reboot Manager - arquivos para o Intune
==============================================

O aplicativo e o arquivo .intunewin da versao, o mesmo para x64 e ARM64.
Este zip traz todo o resto que o centro de administracao do Intune pede.

Guia de implantacao com imagens:
  https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/GUIA-DE-IMPLANTACAO.md

ADMX                 -> Devices > Configuration > Import ADMX (passo 1), com o ADML de ADMX\en-US
                        (o Intune aceita so o en-US; o pt-BR e para o Central Store do Group Policy)
Win32-app\Detect.ps1 -> App Win32 > Detection rules > script personalizado (passo 3)
Compliance           -> conformidade personalizada: script e JSON (passo 4, opcional)
Remediations         -> correcoes: o servico funciona, e lembrete do tempo ligado (passo 5, opcional)

Nenhum destes scripts reinicia o dispositivo.
