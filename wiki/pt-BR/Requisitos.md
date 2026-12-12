# Requisitos

English: [Requirements](Requirements)

Esta página lista o que o dispositivo, o ambiente de gerenciamento e a estação de build precisam ter para usar o Reboot Manager.

## Dispositivos

| Item | Requisito |
|---|---|
| Sistema operacional | Windows 10 22H2 ou Windows 11, x64. |
| ARM64 | O workflow de release gera build ARM64, mas ela **não foi testada em hardware ARM64**. |
| Windows Server e Windows 10 LTSC 2019 ou anterior | Não testados. O alvo suportado é Windows 10 22H2 e Windows 11. |
| Runtime | Nada a instalar: os binários são self-contained (.NET 10 LTS). O pacote ocupa cerca de 183 MB no win-x64 (medido no pacote 1.0.0; 78 MB compactado). |
| Privilégios de instalação | Administrador ou SYSTEM (o Intune executa o app Win32 como Sistema). |
| PowerShell | Windows PowerShell 5.1 para os scripts. Não é necessário PowerShell 7 nem módulos externos. |
| Sessão do usuário | O agente roda na sessão interativa de cada usuário com o token do usuário. O serviço nunca mostra interface. |

O texto de "com suporte em" que aparece nos modelos administrativos é *Windows 10 versão 1809 ou posterior, Windows 11, Windows Server 2019 ou posterior*. Isso descreve onde a política pode ser lida, não o que foi testado: a plataforma-alvo é a da tabela acima. Os testes automatizados rodam no Windows Server 2025 do CI; um cliente Windows 10/11 com usuário conectado ainda não foi testado ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

## Microsoft Intune

| Recurso | Observação |
|---|---|
| App Win32 | Obrigatório para distribuir o produto. Veja [Intune: app Win32](Intune-App-Win32). |
| Importação de ADMX | Em preview na Microsoft. Aceita apenas o ADML `en-US`. Veja [Intune: importação de ADMX](Intune-Importacao-ADMX). |
| Remediations (Correções) | Opcional. Exige licença Windows Enterprise E3/E5, Education A3/A5 ou Windows VDA (requisito da Microsoft). Veja [Intune: Remediations](Intune-Correcoes). |
| Custom Compliance | Opcional. Veja [Intune: Custom Compliance](Intune-Conformidade-Personalizada). |
| Microsoft Win32 Content Prep Tool | Necessária para gerar o `.intunewin`. **Não** é distribuída neste repositório: baixe da Microsoft. |

## Group Policy

* Active Directory com Central Store ou `PolicyDefinitions` local. Copie o ADMX e as duas pastas de ADML. O ADML `pt-BR` funciona em Group Policy; no Intune só o `en-US` é aceito. Veja [Implantação via Group Policy](Implantacao-via-Group-Policy).
* Todas as políticas são de **computador** (`Machine`) e gravam em `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`.

## Estação de build

| Item | Requisito |
|---|---|
| .NET SDK | Versão de `global.json`: `10.0.100` com `rollForward: latestFeature`. |
| Python | 3.10 ou superior, só biblioteca padrão (gerador de políticas e validação estática). |
| PowerShell | Windows PowerShell 5.1 para `build\Build.ps1` e `build\Build-IntunePackage.ps1`. |
| Testes de scripts | Pester 5.7.1 e PSScriptAnalyzer (Windows). |

Os projetos exclusivos do Windows compilam em Linux ou macOS por causa de `EnableWindowsTargeting`, mas só executam no Windows. Veja [Compilando o código](Compilando-o-Codigo).

## Rede

O produto não faz chamadas de rede por padrão e não envia telemetria. O download remoto de imagens de identidade visual (`AllowRemoteBranding`) vem **desabilitado** e, quando habilitado, só acessa os hosts listados em `AllowedBrandingHosts`. Veja [Identidade visual](Identidade-Visual) e [Privacidade](Privacidade).

## Veja também

* [Limitações conhecidas](Limitacoes-Conhecidas)
* [Modelo de segurança](Modelo-de-Seguranca)
