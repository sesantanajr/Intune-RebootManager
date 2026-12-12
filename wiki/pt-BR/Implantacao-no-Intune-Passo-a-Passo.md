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
| 3 | App Win32 (`…-x64-Intel-AMD.intunewin` ou `…-ARM64.intunewin`) | Apps > Windows | Sim |
| 4 | Script e política de conformidade personalizada | Devices > Compliance | Opcional |
| 5 | Correções (saúde e tempo ligado) | Devices > Scripts and remediations | Opcional |

Comece por um grupo piloto e com o perfil em modo de auditoria (veja
[Estratégia de implantação](Estrategia-de-Implantacao)).

## Escolha um perfil

Os sete perfis de referência mudam só os valores abaixo (Critical e SharedDevices acrescentam algumas configurações, veja
[Perfis de referência](Perfis-de-Referencia)). O que fica *Not configured* usa o padrão do produto.

| Perfil | O que o usuário recebe | Enable Audit Mode | Select Management Mode | Enable Mandatory Restart | Tempo máximo ligado (h) | Primeiro lembrete (h) | Sequência de adiamento (min) | Máximo de adiamentos | Contagem final (min) |
|---|---|---|---|---|---|---|---|---|---|
| Audit | Nada: só registra em log | **Enabled** | Audit only | Not configured | 168 | 120 | | | |
| NotificationOnly | Lembretes, nunca reinicia sozinho | Disabled | Notify only | Disabled | 168 | 120 | 480,240,120,60,30 | 5 | |
| Relaxed | Reinicia depois de 14 dias | Disabled | Enforce | Enabled | 336 | 240 | 1440,720,480,240,120,60 | 6 | 30 |
| **Balanced** | Reinicia depois de 7 dias | Disabled | Enforce | Enabled | 168 | 120 | 480,240,120,60,30 | 5 | 15 |
| Strict | Reinicia depois de 5 dias | Disabled | Enforce | Enabled | 120 | 96 | 240,120,60,30 | 4 | 15 |
| Critical | Reinicia depois de 3 dias | Disabled | Enforce | Enabled | 72 | 48 | 120,60,30 | 3 | 10 |
| SharedDevices | Reinicia depois de 7 dias, em janela noturna | Disabled | Enforce | Enabled | 168 | 120 | 240,120,60 | 3 | 15 |

**Piloto sugerido:** uma semana com **Audit** (confira nos logs quem teria recebido lembrete), uma semana com
**NotificationOnly** (o usuário vê os lembretes, nada reinicia) e depois **Balanced**. Você edita o mesmo perfil de
configuração a cada etapa; não precisa criar outro. Os passos abaixo usam os valores do Balanced.

## Antes de começar

1. Baixe os arquivos da [versão 1.0.0](https://github.com/sesantanajr/Intune-RebootManager/releases/tag/v1.0.0)
   (quatro arquivos, links diretos abaixo). O `.intunewin` foi gerado no GitHub Actions com o Microsoft Win32 Content Prep Tool, baixado da
   Microsoft durante o build e com a assinatura da Microsoft conferida; a ferramenta não faz parte deste repositório.

   | Arquivo | O que é |
   |---|---|
   | [Intune-RebootManager-1.0.0-x64-Intel-AMD.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager-1.0.0-x64-Intel-AMD.intunewin) | App Win32 para dispositivos **Intel e AMD** (x64, também chamado de amd64): quase todos os PCs. Passo 3 |
   | [Intune-RebootManager-1.0.0-ARM64.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager-1.0.0-ARM64.intunewin) | App Win32 para dispositivos **Arm** (Snapdragon). Passo 3 |
   | [Intune-RebootManager-1.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager-1.0.0-Intune-files.zip) | Todo o resto, igual para os dois: `ADMX` (passo 1), `Win32-app\Detect.ps1` (passo 3), `Compliance` (passo 4), `Remediations` (passo 5) e um `README.txt` |
   | [SHA256SUMS.txt](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/SHA256SUMS.txt) | SHA-256 dos três arquivos acima |

   Baixe um `.intunewin` (ou os dois, se tiver dispositivos Arm) e o zip, e extraia o zip.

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
ativado. Se faltar qualquer uma, o produto só notifica.
Na primeira semana do piloto, use a linha **Audit** de [Escolha um perfil](#escolha-um-perfil).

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
(`Intune-RebootManager-1.0.0-x64-Intel-AMD.intunewin` ou `Intune-RebootManager-1.0.0-ARM64.intunewin`). O Intune lê o arquivo de instalação (`Install.ps1`) e o
tamanho. As capturas usam o pacote arm64.

![Arquivo do pacote: o .intunewin ARM64](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/20-win32-package-file.png)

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
x64-Intel-AMD, **ARM64** para o pacote ARM64). Sistema mínimo **Windows 10 22H2** (a captura mostra 1809; o produto é feito para Windows 10 22H2 e Windows 11).
O pacote ARM64 ainda não foi testado em hardware Arm.

![Requisitos: ARM64 e Windows 10 1809](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/25-win32-requirements.png)

**Detection rules**: *Rules format* = **Use a custom detection script**, arquivo `Win32-app\Detect.ps1` do
zip de arquivos do Intune (o mesmo para x64 e ARM64). *Run script as 32-bit process on 64-bit clients* = **No**. *Enforce script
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

O que esperar: a chave do registro lista os valores do perfil, o serviço está **Running** e o `status` mostra
`Mode: AuditOnly` (perfil Audit), `NotifyOnly` (NotificationOnly) ou `MandatoryRestart` (Balanced e os outros perfis que
reiniciam). Se o modo não for o esperado, o perfil ainda não chegou ao dispositivo ou falta uma das três configurações.

Logs (formato CMTrace): `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs` em dispositivos do Intune (padrão), senão
`C:\ProgramData\Jornada365\RebootManager\Logs`; e o log de eventos *Application*, origem `Jornada365-RebootManager`. Veja
[Registros de log](Registros-de-Log) e [Solução de problemas](Solucao-de-Problemas).

## O que o usuário vê

Com NotificationOnly ou um perfil que reinicia, o usuário recebe notificações do Windows e, a partir do estágio de aviso,
esta janela (imagens geradas pelo aplicativo real em modo de pré-visualização, com dados de exemplo). Outros estágios e
temas: [Notificações](Notificacoes).

| Lembrete (aviso) | Contagem final |
|---|---|
| ![Janela de lembrete, estágio de aviso](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Warning-light.png) | ![Janela de contagem final](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-FinalCountdown-light.png) |

Fechar a janela nunca concede adiamento. Quando os adiamentos acabam, começa a contagem final e o dispositivo reinicia ao
fim dela (só nos perfis que reiniciam).

## O que ainda não foi testado

Segundo o [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md): as notificações e a janela em uma sessão real de usuário no Windows 10/11, uma
reinicialização automática real, a instalação do app Win32 pelo Intune em um dispositivo, a implantação das Remediations e
hardware ARM64. O serviço, o instalador e o tratamento das políticas foram testados de ponta a ponta no Windows Server 2025
do CI. Por isso o piloto começa em modo de auditoria.

## Removendo os objetos

Exclua na ordem inversa: atribuições, política de conformidade, script de descoberta, app Win32, perfil de
configuração e, por último, o ADMX importado (o Intune não exclui um ADMX que ainda é usado por um perfil).
