Intune Reboot Manager - Intune files
====================================

The Win32 app itself is the .intunewin file of the release (x64-Intel-AMD or ARM64).
This zip has everything else the Intune admin center asks for. The files are the
same for x64 and ARM64 devices.

Deployment guide with screenshots:
  https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/DEPLOYMENT-GUIDE.md

Folder           File                               Where it goes in Intune
---------------  ---------------------------------  --------------------------------------------
ADMX             Intune-RebootManager.admx          Devices > Configuration > Import ADMX (step 1)
ADMX\en-US       Intune-RebootManager.adml          Same import: Intune accepts only the en-US ADML
ADMX\pt-BR       Intune-RebootManager.adml          Group Policy Central Store only (not Intune)
Win32-app        Detect.ps1                         Win32 app > Detection rules > custom script (step 3)
Compliance       Discovery-RebootCompliance.ps1     Compliance > Scripts (step 4)
Compliance       RebootCompliance.json              Compliance policy > Custom compliance (step 4)
Remediations     Detect-/Remediate-RebootManagerHealth.ps1   Remediation: agent health (step 5, optional)
Remediations     Detect-/Remediate-RebootCompliance.ps1      Remediation: uptime reminder (step 5, optional)

None of these scripts restarts the device.


Intune Reboot Manager - arquivos para o Intune
==============================================

O app Win32 e o arquivo .intunewin da versao (x64-Intel-AMD ou ARM64). Este zip traz
todo o resto que o centro de administracao do Intune pede. Os arquivos sao os mesmos
para dispositivos x64 e ARM64.

Guia de implantacao com capturas de tela:
  https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/GUIA-DE-IMPLANTACAO.md

ADMX                 -> Devices > Configuration > Import ADMX (passo 1), com o ADML de ADMX\en-US
                        (o Intune aceita so o en-US; o pt-BR e para o Central Store do Group Policy)
Win32-app\Detect.ps1 -> App Win32 > Detection rules > script personalizado (passo 3)
Compliance           -> conformidade personalizada: script e JSON (passo 4)
Remediations         -> Remediations de saude do agente e de tempo ligado (passo 5, opcional)

Nenhum destes scripts reinicia o dispositivo.
