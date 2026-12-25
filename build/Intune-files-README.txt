Intune Reboot Manager - files for the Intune admin center
=========================================================

The app itself is the .intunewin file of the same release: one file for x64 and
ARM64 devices. This ZIP file has everything else that Intune asks for.

Deployment guide with pictures:
  https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/DEPLOYMENT-GUIDE.md

Folder           File                               Where it goes in Intune
---------------  ---------------------------------  --------------------------------------------
ADMX             Intune-RebootManager.admx          Devices > Configuration > Import ADMX (step 1)
ADMX\en-US       Intune-RebootManager.adml          Same import: Intune accepts only the en-US ADML
ADMX\pt-BR       Intune-RebootManager.adml          Group Policy Central Store only (not Intune)
Win32-app        Detect.ps1                         Win32 app > Detection rules > custom script (step 3)
Compliance       Discovery-RebootCompliance.ps1     Compliance > Scripts (step 4)
Compliance       RebootCompliance.json              Compliance policy > Custom compliance (step 4)
Remediations     Detect-/Remediate-RebootManagerHealth.ps1   Remediation: health of the app (step 5, optional)
Remediations     Detect-/Remediate-RebootCompliance.ps1      Remediation: uptime reminder (step 5, optional)

Do you use version 1.0? Read "Upgrade and uninstall" in the wiki first: the new
ADMX can be imported next to the old one, and 2.0 also works with the old one.
  https://github.com/sesantanajr/Intune-RebootManager/wiki/Upgrade-and-Uninstall

None of these scripts restarts the device.


Intune Reboot Manager - arquivos para o centro de administracao do Intune
=========================================================================

O aplicativo e o arquivo .intunewin da mesma versao: um so arquivo para
dispositivos x64 e ARM64. Este ZIP traz todo o resto que o Intune pede.

Guia de implantacao com imagens:
  https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/GUIA-DE-IMPLANTACAO.md

ADMX                 -> Devices > Configuration > Import ADMX (passo 1), com o ADML de ADMX\en-US
                        (o Intune aceita so o en-US; o pt-BR e para o Central Store do Group Policy)
Win32-app\Detect.ps1 -> App Win32 > Detection rules > script personalizado (passo 3)
Compliance           -> conformidade personalizada: script e JSON (passo 4)
Remediations         -> Remediations de saude do aplicativo e de tempo ligado (passo 5, opcional)

Usa a versao 1.0? Leia antes "Atualizacao e desinstalacao" na wiki: o ADMX novo
pode ser importado ao lado do antigo, e a 2.0 tambem funciona com o antigo.
  https://github.com/sesantanajr/Intune-RebootManager/wiki/Atualizacao-e-Desinstalacao

Nenhum destes scripts reinicia o dispositivo.
