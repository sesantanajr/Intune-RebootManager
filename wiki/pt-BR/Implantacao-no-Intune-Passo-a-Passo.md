# Implantação no Intune passo a passo

English: [Intune deployment step by step](Intune-Deployment-Step-by-Step)

Este guia implanta o Intune Reboot Manager com o Microsoft Intune. As 29 capturas de tela foram feitas em um tenant real em
12 de dezembro de 2026. Os objetos das capturas foram criados **sem nenhuma atribuição**, então não chegaram a nenhum
dispositivo. A conta, o nome do tenant e os demais objetos desse tenant estão borrados ou substituídos.

O portal do Intune aparece em inglês nas capturas; os nomes dos menus estão em inglês no texto para você achá-los.

O que você vai criar:

| Ordem | Objeto no Intune | Onde | Obrigatório |
|---|---|---|---|
| 1 | ADMX importado (`Intune-RebootManager.admx` + ADML en-US) | Devices > Configuration > Import ADMX | Sim |
| 2 | Perfil de configuração a partir do modelo importado | Devices > Configuration > Policies | Sim |
| 3 | App Win32 (`Install.intunewin`) | Apps > Windows | Sim |
| 4 | Script e política de conformidade personalizada | Devices > Compliance | Opcional |
| 5 | Correções (saúde e tempo ligado) | Devices > Scripts and remediations | Opcional |

Comece por um grupo piloto e com o perfil em modo de auditoria (veja
[Estratégia de implantação](Estrategia-de-Implantacao)). Os valores abaixo são do perfil de
referência **Balanced**, que reinicia o dispositivo automaticamente depois de 7 dias.

## Antes de começar

1. Baixe os arquivos da [versão 1.0.0](https://github.com/sesantanajr/Intune-RebootManager/releases/tag/v1.0.0)
   (links diretos abaixo). O `.intunewin` foi gerado no GitHub Actions com o Microsoft Win32 Content Prep Tool, baixado da
   Microsoft durante o build e com a assinatura da Microsoft conferida; a ferramenta não faz parte deste repositório.

   | Arquivo | Uso |
   |---|---|
   | [Intune-RebootManager.admx](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager.admx) | ADMX, passo 1 |
   | [Intune-RebootManager.adml](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager.adml) | ADML en-US, passo 1 |
   | [Intune-RebootManager-1.0.0-win-x64.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager-1.0.0-win-x64.intunewin) | App Win32, dispositivos x64, passo 3 |
   | [Intune-RebootManager-1.0.0-win-arm64.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager-1.0.0-win-arm64.intunewin) | App Win32, dispositivos Arm64, passo 3 |
   | [Detect-win-x64.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Detect-win-x64.ps1) | Script de detecção do app Win32, passo 3 |
   | [Discovery-RebootCompliance.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Discovery-RebootCompliance.ps1) | Script de descoberta da conformidade, passo 4 |
   | [RebootCompliance.json](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/RebootCompliance.json) | Regras da conformidade, passo 4 |
   | [Detect-RebootManagerHealth.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Detect-RebootManagerHealth.ps1) | Correção: saúde do agente, detecção, passo 5 |
   | [Remediate-RebootManagerHealth.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Remediate-RebootManagerHealth.ps1) | Correção: saúde do agente, correção, passo 5 |
   | [Detect-RebootCompliance.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Detect-RebootCompliance.ps1) | Correção: tempo ligado, detecção, passo 5 |
   | [Remediate-RebootCompliance.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Remediate-RebootCompliance.ps1) | Correção: tempo ligado, correção, passo 5 |
   | [SHA256SUMS.txt](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/SHA256SUMS.txt) | SHA-256 de todos os arquivos |

2. Você precisa da função Intune Administrator (ou de uma função personalizada que gerencie configuração, apps e
   conformidade).
3. As Correções (Remediations) exigem a verificação de licença do Windows ativada no tenant (passo 5).

## Passo 1: importar o ADMX

*Devices > Configuration > Import ADMX > Import.*

Envie o `Intune-RebootManager.admx` e, como ADML do idioma padrão, o `en-US/Intune-RebootManager.adml`. O Intune aceita
um único ADML por importação, em inglês. O ADML pt-BR é para Group Policy (Central Store).

![ADMX e ADML selecionados no assistente de importação](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/01-admx-import-files.png)

Selecione **Next**, confira o resumo e selecione **Create**.

![Revisão da importação do ADMX](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/02-admx-import-review.png)

O envio leva alguns segundos. Selecione **Refresh** até o status ficar **Available**.

![Intune-RebootManager.admx com status Available](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/03-admx-imported-available.png)

Se a importação falhar, veja [Intune: importação do ADMX](Intune-Importacao-ADMX) (namespace já em
uso, tamanho do arquivo, idioma do ADML).

## Passo 2: criar o perfil de configuração

*Devices > Configuration > Policies > Create > New Policy.* Plataforma **Windows 10 and later**, tipo de perfil
**Templates**, modelo **Imported Administrative templates**.

![Criar perfil: Windows 10 and later, Templates, Imported Administrative templates](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/04-profile-create-imported-templates.png)

**Basics**: dê ao perfil um nome e uma descrição que digam qual perfil de referência ele aplica.

![Dados básicos do perfil](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/05-profile-basics.png)

**Configuration settings**: abra *Computer Configuration > Jornada 365 > Intune Reboot Manager*. As configurações estão
agrupadas em categorias, iguais às do editor de Group Policy.

![Categorias do modelo importado](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/06-profile-categories.png)

Use a caixa de filtro para achar cada configuração, abra, escolha **Enabled** (ou **Disabled**) e o valor, e selecione
**OK**. Perfil Balanced:

| Configuração | Estado | Valor | Valor no registro |
|---|---|---|---|
| Enable Audit Mode | **Disabled** | | `AuditMode` = 0 |
| Select Management Mode | Enabled | Enforce (restart at the deadline) | `ManagementMode` = 2 |
| Enable Mandatory Restart | Enabled | | `MandatoryRestart` = 1 |
| Configure Maximum Uptime | Enabled | 168 | `MaximumUptimeHours` |
| Configure Initial Warning Threshold | Enabled | 120 | `WarningThresholdHours` |
| Configure Snooze Sequence | Enabled | 480,240,120,60,30 | `SnoozeSequence` |
| Configure Maximum Snoozes | Enabled | 5 | `MaximumSnoozes` |
| Configure Final Countdown | Enabled | 15 | `FinalCountdownMinutes` |

O reinício automático exige as três condições: Audit Mode desativado, Management Mode = Enforce e Mandatory Restart
ativado. Se faltar qualquer uma, o produto só notifica. No piloto, deixe **Enable Audit Mode** ativado primeiro.

![Select Management Mode em Enforce](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/07-profile-management-mode-enforce.png)

![Configure Maximum Uptime com 168 horas](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/08-profile-maximum-uptime.png)

Cada configuração mostra no texto de ajuda o valor no registro, o padrão, a faixa, as dependências e o impacto
operacional. A lista completa das 101 configurações está na [Referência de políticas](Referencia-de-Politicas);
os outros seis perfis de referência estão em [Perfis de referência](Perfis-de-Referencia).

**Scope tags**: mantenha *Default*, a menos que o seu tenant use scope tags.

**Assignments**: adicione o grupo de dispositivos piloto. A captura mostra o perfil de documentação **sem grupo**.

![Etapa de atribuições sem grupos](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/09-profile-assignments-none.png)

**Review + create**: confira se todas as configurações aparecem e selecione **Create**.

![Revisão com as oito configurações do Balanced](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/10-profile-review.png)

![O novo perfil na lista de políticas](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/11-profile-created.png)

## Passo 3: adicionar o app Win32

*Apps > Windows > Create*, tipo **Windows app (Win32)** e **Select**.

![Tipo de app: Windows app (Win32)](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/19-win32-app-type.png)

**App information**: selecione **Select app package file** e escolha o `.intunewin` da arquitetura dos dispositivos
(`Intune-RebootManager-1.0.0-win-x64.intunewin` ou `-win-arm64`). O Intune lê o arquivo de instalação (`Install.ps1`) e o
tamanho. As capturas usam o pacote arm64.

![Arquivo do pacote: Intune-RebootManager-1.0.0-win-arm64.intunewin](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/20-win32-package-file.png)

Preencha nome, descrição, publicador (*Jornada 365* ou a sua organização) e versão. A URL de informação e o logotipo são
opcionais; o logotipo é o `assets/branding/app-icon-256.png`.

![Informações do app](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/21-win32-app-information.png)

![Desenvolvedor e logotipo](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/22-win32-app-information-logo.png)

**Program**:

| Campo | Valor |
|---|---|
| Install command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1` |
| Uninstall command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1` |
| Installation time required | 60 minutos (padrão) |
| Install behavior | **System** |
| Device restart behavior | **No specific action** (o instalador nunca reinicia o dispositivo; o padrão é *App install may force a device restart*) |
| Return codes | Mantenha a lista padrão. Os scripts retornam 0 (sucesso), 1 (falha) e 1603 (falha na verificação do pacote) |

O `-ExecutionPolicy Bypass` vale só para aquele processo; o produto nunca altera a política de execução da máquina.

![Program: comandos de instalação e desinstalação, System, No specific action](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/23-win32-program.png)

![Códigos de retorno padrão](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/24-win32-return-codes.png)

**Requirements**: *Check operating system architecture* = **Yes** e marque a arquitetura do pacote (**x64** para o pacote
x64, **ARM64** para o pacote arm64). Sistema mínimo **Windows 10 1809**.

![Requisitos: ARM64 e Windows 10 1809](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/25-win32-requirements.png)

**Detection rules**: *Rules format* = **Use a custom detection script**, arquivo `Detect-win-x64.ps1` (ou
`Detect-win-arm64.ps1`) da versão publicada. *Run script as 32-bit process on 64-bit clients* = **No**. *Enforce script
signature check* = **No**, a menos que você assine o script. O script informa "detectado" só quando o serviço e os
binários existem e a versão instalada é 1.0.0 ou mais nova.

![Regras de detecção: script personalizado](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/26-win32-detection-script.png)

**Dependencies** e **Supersedence**: nenhuma na 1.0.0.

**Assignments**: adicione o grupo de dispositivos piloto em **Required**. A captura mostra o app de documentação **sem
atribuição**.

![Atribuições: nenhuma](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/27-win32-assignments-none.png)

**Review + create**: confira o resumo e selecione **Create**. O Intune envia o pacote (cerca de um minuto para 75-80 MB);
mantenha a página aberta até a notificação dizer que o envio terminou.

![Revisão](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/28-win32-review.png)

![App criado: Assigned = No](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/29-win32-created.png)

Mais detalhes (códigos de retorno, o que o instalador faz, atualizações): [Intune: app Win32](Intune-App-Win32).

## Passo 4 (opcional): conformidade personalizada

A conformidade personalizada marca o dispositivo como não conforme quando o agente não está instalado, o serviço está
parado ou o tempo ligado passou do limite. Ela nunca reinicia nada.

### 4a. Script de descoberta

*Devices > Compliance > Scripts > Add > Windows 10 and later.*

![Dados básicos do script de descoberta](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/13-compliance-script-basics.png)

**Settings**: envie o `Discovery-RebootCompliance.ps1`.

![Discovery-RebootCompliance.ps1 carregado](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/14-compliance-script-upload.png)

Mantenha **Run this script using the logged on credentials = No**, **Enforce script signature check = No** (a menos que
você assine o script) e **Run script in 64 bit PowerShell Host = Yes**.

![Opções do script de descoberta](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/15-compliance-script-options.png)

Selecione **Next** e **Create**. O script pode levar um minuto para aparecer na lista.

### 4b. Política de conformidade

*Devices > Compliance > Policies > Create policy*, plataforma **Windows 10 and later**, tipo **Windows 10/11 compliance
policy**. Em **Compliance settings > Custom Compliance** escolha **Require**, selecione o script de descoberta e envie o
`RebootCompliance.json`. O Intune valida o JSON e lista as três regras.

![Custom Compliance com o script de descoberta e o RebootCompliance.json](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/16-compliance-policy-custom-json.png)

Regras do `RebootCompliance.json`:

| Configuração | Operador | Valor |
|---|---|---|
| RebootManagerInstalled | IsEquals | True |
| ServiceRunning | IsEquals | True |
| WithinMaximumUptime | IsEquals | True |

**Actions for noncompliance**: mantenha *Mark device noncompliant* e adicione um período de carência se as suas
políticas de Acesso Condicional usam conformidade. **Assignments**: o grupo de dispositivos piloto (nenhum na captura).

![Revisão da política de conformidade](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/17-compliance-policy-review.png)

![Política de conformidade criada, sem dispositivos porque não tem atribuição](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/18-compliance-policy-created.png)

Mais detalhes: [Intune: conformidade personalizada](Intune-Conformidade-Personalizada).

## Passo 5 (opcional): correções (Remediations)

*Devices > Scripts and remediations > Remediations > Create.* Há dois pacotes de scripts:

| Pacote | Script de detecção | Script de correção | O que a correção faz |
|---|---|---|---|
| Saúde do agente | `Detect-RebootManagerHealth.ps1` | `Remediate-RebootManagerHealth.ps1` | Restaura e inicia o serviço (nunca reinstala; avisa quando o app Win32 precisa ser reimplantado) |
| Tempo ligado | `Detect-RebootCompliance.ps1` | `Remediate-RebootCompliance.ps1` | Pede ao serviço uma avaliação imediata, para o usuário receber o aviso atual. Nunca reinicia o dispositivo |

Rode os dois como SYSTEM no PowerShell de 64 bits. Uma execução diária basta.

As Correções exigem a verificação de licença do Windows. Se **Create** estiver desabilitado, ative antes em *Tenant
administration > Connectors and tokens > Windows data* (ou confirme as suas licenças). No tenant de documentação essa
opção está desligada, por isso o botão aparece desabilitado.

![Remediations: Create desabilitado até ativar a verificação de licença do Windows](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/12-remediations-license-prereq.png)

Mais detalhes: [Intune: correções](Intune-Correcoes).

## Passo 6: conferir um dispositivo piloto

Em um dispositivo do grupo piloto, depois da próxima sincronização com o Intune:

```powershell
# Valores de política recebidos do Intune
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
# Serviço e estado efetivo
Get-Service J365RebootManager
& 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe' status
```

Logs: `C:\ProgramData\Jornada365\RebootManager\Logs` (formato CMTrace) e o log de eventos *Application*, origem
`Jornada365-RebootManager`. Veja [Solução de problemas](Solucao-de-Problemas).

## Removendo os objetos

Exclua na ordem inversa: atribuições, política de conformidade, script de descoberta, app Win32, perfil de
configuração e, por último, o ADMX importado (o Intune não exclui um ADMX que ainda é usado por um perfil).
