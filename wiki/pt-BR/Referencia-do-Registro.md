# Referência do registro

English: [Registry Reference](Registry-Reference)

Esta página lista todas as chaves de registro que o Reboot Manager lê ou grava: a chave de **política** (entrada, definida por Intune ou Group Policy), a chave do **produto** e a subchave **Status** (saída, gravadas pelo instalador e pelo serviço) e o registro do **AppUserModelID** do usuário. Os valores individuais de política estão em [Referência de políticas](Referencia-de-Politicas). Todos os caminhos de `HKLM` são lidos e gravados na **visão de 64 bits** do registro.

## Resumo

| Chave | Quem grava | Finalidade |
|---|---|---|
| `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` | Intune (ADMX) ou Group Policy | Política: 101 políticas, 114 valores. Somente leitura para o produto. |
| `HKLM\SOFTWARE\Jornada365\RebootManager` | `Install.ps1` (e `ShortcutPath`, o serviço) | Registro do produto: versão, caminho, data de instalação. |
| `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | Serviço | Status do ciclo para relatórios, detecção e conformidade. |
| `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` | Agente (por usuário) | Nome e ícone do remetente das notificações toast. |

## Chave de política

`HKLM\SOFTWARE\Policies\Jornada365\RebootManager`

* O produto **só lê** essa chave; nunca a altera.
* Os nomes dos valores não diferenciam maiúsculas de minúsculas na leitura; use os nomes exatos da [Referência de políticas](Referencia-de-Politicas).
* Valores de texto exigem `REG_SZ` (ou `REG_EXPAND_SZ`; variáveis de ambiente **não** são expandidas) e respeitam o limite de caracteres da política. Valores numéricos devem ser `REG_DWORD`; `REG_QWORD` e texto com um inteiro decimal (sem hexadecimal nem unidades) também são aceitos, e o número precisa estar na faixa da política. Qualquer outro tipo ou valor fora da faixa torna a política inválida.
* Valores desconhecidos são ignorados com um aviso no log `Policy`.
* A chave ausente significa "tudo não configurado": valem os padrões do produto, que só auditam.
* O serviço observa `HKLM\SOFTWARE\Policies` e relê a política cerca de 3 segundos após uma mudança; se a observação falhar, relê no intervalo de avaliação (`EvaluationInterval`, padrão 15 minutos).
* Uma política **inválida** nunca causa reinicialização automática: o serviço usa a última política válida conhecida (para exibição) ou, na falta dela, os padrões de auditoria, e registra o evento 1101.
* Antes de uma reinicialização automática, o serviço lê a política de novo e cancela o pedido se ela não permitir mais.

Exemplo de leitura:

```powershell
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
RebootManager.Diagnostics.exe effective-policy
```

## Chave do produto

`HKLM\SOFTWARE\Jornada365\RebootManager`

| Valor | Tipo | Gravado por | Conteúdo |
|---|---|---|---|
| `Version` | `REG_SZ` | `Install.ps1` | Versão instalada, copiada de `manifest.json` (por exemplo, `1.0.0`). Usada pela regra de detecção do Win32. |
| `InstallPath` | `REG_SZ` | `Install.ps1` | Pasta de instalação (`C:\Program Files\Jornada365\RebootManager`). |
| `InstalledUtc` | `REG_SZ` | `Install.ps1` | Data e hora UTC da instalação, em formato ISO 8601 de ida e volta (`o`). |
| `ShortcutPath` | `REG_SZ` | Serviço | Caminho do atalho do menu Iniciar que carrega o AppUserModelID (nome derivado de `ApplicationDisplayName`). |

O `Uninstall.ps1` remove a chave inteira, incluindo `Status`.

## Subchave Status

`HKLM\SOFTWARE\Jornada365\RebootManager\Status`

O serviço grava estes valores a **cada avaliação** quando `ComplianceReporting = 1` (padrão). Com `ComplianceReporting = 0`, o serviço **apaga** a subchave `Status`. A subchave herda as permissões padrão de `HKLM\SOFTWARE` (o produto não as altera) e é gravada somente pelo serviço.

| Valor | Tipo | Conteúdo |
|---|---|---|
| `State` | `REG_SZ` | Estado do ciclo: `Disabled`, `Monitoring`, `Warning`, `Snoozed`, `DeferredByException`, `FinalWarning`, `RestartPending`, `RestartInitiated`, `RestartCompleted`, `PolicyError`, `Recovery` ou `AuditOnly`. Veja [Como funciona o ciclo](Como-Funciona-o-Ciclo). |
| `Mode` | `REG_SZ` | Modo efetivo (`Disabled`, `AuditOnly`, `NotifyOnly`, `GracefulRestart`, `MandatoryRestart` ou `ForceRestartAfterCountdown`). |
| `Stage` | `REG_SZ` | Estágio da notificação: `None`, `Normal`, `Warning`, `Critical` ou `FinalCountdown`. |
| `Compliance` | `REG_SZ` | `Compliant`, `WarningPeriod`, `Overdue` ou `NotEvaluated`. |
| `UptimeHours` | `REG_SZ` | Uptime do ciclo em horas, com duas casas decimais e ponto como separador (cultura invariante). |
| `LastValidBootUtc` | `REG_SZ` | Início do ciclo atual: último boot válido, UTC, formato ISO 8601 (`o`). |
| `LastValidBootKind` | `REG_SZ` | Tipo do último boot válido (`FirstObservation`, `StateRecovery`, `ColdBootAfterRestart`, `ColdBootAfterShutdown`, `ColdBootUnexpected`, `ColdBootUnknownCause` ou `HybridBoot`). |
| `DeadlineUtc` | `REG_SZ` | Prazo em UTC (ISO 8601) ou vazio quando não há prazo. |
| `SnoozesUsed` | `REG_DWORD` | Adiamentos usados no ciclo. |
| `SnoozesRemaining` | `REG_SZ` | Número de adiamentos restantes ou `unlimited`. |
| `PendingUpdateRestart` | `REG_DWORD` | 1 se o Windows aguarda uma reinicialização pendente; 0 caso contrário. |
| `PolicyValid` | `REG_DWORD` | 1 se a política é válida; 0 se não. |
| `PolicyHash` | `REG_SZ` | SHA-256 (hexadecimal) dos valores efetivos da política. |
| `CycleId` | `REG_SZ` | Identificador do ciclo atual. |
| `LastEvaluationUtc` | `REG_SZ` | Última avaliação do serviço (UTC, ISO 8601). A correção de saúde a usa para detectar um serviço parado. |
| `Version` | `REG_SZ` | Versão do serviço em execução. |

Observações:

* O status é um retrato da última avaliação, não um histórico. Para o histórico, use [Registros de log](Registros-de-Log) e [IDs de evento](IDs-de-Evento).
* O uptime do ciclo não é o uptime do Windows: veja [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup).
* Os scripts de [Correções](Intune-Correcoes) e [Conformidade personalizada](Intune-Conformidade-Personalizada) e o `Get-Status.ps1` consomem esses valores. Veja [Status e relatórios](Status-e-Relatorios).

```powershell
Get-ItemProperty 'HKLM:\SOFTWARE\Jornada365\RebootManager\Status' |
    Select-Object State, Mode, Stage, Compliance, UptimeHours, DeadlineUtc, SnoozesRemaining, PolicyValid
```

## AppUserModelID do usuário

`HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager`

Gravada pelo **agente** no hive do usuário conectado, para que o Windows exiba o nome e o ícone corretos nas notificações toast.

| Valor | Tipo | Conteúdo |
|---|---|---|
| `DisplayName` | `REG_SZ` | Nome de exibição (`ApplicationDisplayName`, padrão "Reboot Manager"). |
| `IconUri` | `REG_SZ` | Caminho do ícone no cache validado; removido quando não há ícone. |

A desinstalação feita pelo `Uninstall.ps1` **não** remove essa chave de usuário. Veja [Notificações](Notificacoes) e [Atualização e desinstalação](Atualizacao-e-Desinstalacao).

## Outros locais relacionados (arquivos, serviço, eventos)

| Item | Local |
|---|---|
| Binários e scripts | `C:\Program Files\Jornada365\RebootManager` e `Scripts\` |
| Dados | `C:\ProgramData\Jornada365\RebootManager` (`State`, `Cache`, `Assets`, `Logs`, `Diagnostics`) |
| Serviço | `J365RebootManager` ("Jornada 365 Reboot Manager") |
| Origem de eventos | `Jornada365-RebootManager` no log Aplicativo |

## Veja também

* [Referência de políticas](Referencia-de-Politicas)
* [Status e relatórios](Status-e-Relatorios)
* [Modelo de segurança](Modelo-de-Seguranca)
