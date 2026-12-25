# IDs de evento

English: [Event IDs](Event-IDs)

Cada decisão ou ocorrência relevante do Reboot Manager tem um identificador numérico fixo. Esta página lista **todos os 39 identificadores** definidos no produto, com o nível, o significado e onde o evento é gravado. O mesmo número aparece no texto do log em arquivo (prefixo `[id]`) e como ID do evento no Log de Eventos do Windows (log Aplicativo, origem `Jornada365-RebootManager`). Os níveis e os locais abaixo foram obtidos do ponto do código em que cada evento é emitido.

## Onde cada evento é gravado

| Local | O que recebe |
|---|---|
| **Arquivo e Log de Eventos** | Eventos emitidos pelo motor de decisão e pelo ciclo de vida do serviço. Vão para o log em arquivo (filtrados por `LogLevel`) e para o Log de Eventos (se `EventLogEnabled` estiver habilitado; eventos Verbose nunca vão). |
| **Somente arquivo** | Mensagens que o serviço grava direto no log, sem passar pelo Log de Eventos: carregamento de política, problemas por valor, comunicação com o agente, imagens, estado. |

Veja [Registros de log](Registros-de-Log) para formato, níveis e retenção.

## Serviço e ciclo de vida (1000 a 1099)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1000 | ServiceStarted | Informação | Arquivo e Log de Eventos | Serviço iniciado: "Service started (version X, policy valid\|invalid)". |
| 1001 | ServiceStopped | Informação | Arquivo e Log de Eventos | Serviço parado: "Service stopped (version X)". A **falha de inicialização** ("Initialization failed: ...") reutiliza o 1001 com nível **Erro**, somente em arquivo. |
| 1002 | ServiceError | Erro | Arquivo e Log de Eventos | Uma avaliação falhou por um erro inesperado ("Evaluation failed (1 of 5), next attempt in 30 s: ..."). Ela é repetida depois de uma pausa crescente. Depois de cinco falhas seguidas, o serviço termina e o Windows o inicia de novo. |
| 1010 | BootValidated | Informação | Arquivo e Log de Eventos | Um boot válido iniciou um novo ciclo: primeira observação do dispositivo, nova sessão de kernel aceita ou boot com Fast Startup aceito pela política. |
| 1011 | BootNotAccepted | Aviso ou Informação | Arquivo e Log de Eventos | Nova sessão de kernel **não aceita** pela política, então o uptime continua acumulando. Aviso para um desligamento completo recusado (`AcceptFullShutdown = 0`); Informação para um boot com Fast Startup recusado. |
| 1012 | ClockChanged | Aviso | Arquivo e Log de Eventos | Mudança de relógio maior que a tolerância (`BootTimeToleranceSeconds`). Os prazos usam relógio monotônico e não se movem. |
| 1013 | ResumeDetected | Informação | Arquivo e Log de Eventos | Retomada de suspensão, hibernação ou Fast Startup detectada (dispositivo parado por mais de 60 s). |
| 1014 | LogonGraceApplied | Informação | Arquivo e Log de Eventos | Um retorno ou um logon adiou a reinicialização pela sua carência ("extension n of 3"). Veja [Prazos e contagem final](Prazos-e-Contagem-Final). |

## Política (1100 a 1199)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1100 | PolicyLoaded | Informação | Somente arquivo (`Policy.log`) | Política carregada na primeira leitura depois da inicialização do serviço (quantidade de valores e hash). |
| 1101 | PolicyInvalid | Erro | Arquivo e Log de Eventos | A política é inválida ou não pôde ser lida ("Policy is invalid (N errors...)"). Os lembretes continuam com a última política válida, e nada reinicia automaticamente; sem uma política válida anterior valem os padrões, e o produto só observa. Em `Policy.log`, cada problema também é gravado com este ID (Erro ou Aviso), por exemplo "Policy key could not be read". |
| 1102 | PolicyChanged | Informação | Somente arquivo (`Policy.log`) | Uma política alterada passou a valer, depois de ficar dez segundos sem mudar (novo hash). |
| 1103 | ModeChanged | Informação | Arquivo e Log de Eventos | O modo efetivo mudou ("Effective mode: X"). Quando a política passa a reiniciar o dispositivo depois de lembretes sem reinicialização, a mensagem acrescenta que os lembretes recomeçam com o aviso mínimo da política. Veja [Modos de reinicialização](Modos-de-Reinicializacao). |

## Notificações (1200 a 1299)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1200 | WarningThresholdReached | Informação | Arquivo e Log de Eventos | O período de aviso começou, com o primeiro lembrete. Em auditoria, a mensagem começa com `[Audit]` e nada é exibido. |
| 1201 | NotificationShown | Informação | Arquivo e Log de Eventos | Um lembrete foi exibido (canal, número e estágio do lembrete). |
| 1202 | NotificationFailed | Aviso | Arquivo e Log de Eventos | O canal de notificação falhou (por exemplo, o toast não pôde ser enviado). Veja [Notificações](Notificacoes). |
| 1203 | NotificationClosed | Informação | Arquivo e Log de Eventos | O usuário fechou o lembrete sem escolher. Nunca concede nem consome adiamento. |
| 1204 | NotificationIgnored | Informação | Arquivo e Log de Eventos | O lembrete ficou sem interação até o tempo limite (`IgnoredNotificationTimeoutMinutes`). |

## Adiamentos e agendamento (1300 a 1399)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1300 | SnoozeRequested | Informação | Arquivo e Log de Eventos | Pedido de adiamento recebido, com o solicitante e a duração. |
| 1301 | SnoozeGranted | Informação | Arquivo e Log de Eventos | Adiamento concedido, com o número e a duração. |
| 1302 | SnoozeRejected | Informação | Arquivo e Log de Eventos | Adiamento recusado, com o motivo (por exemplo, sem adiamentos, contagem ativa, reinicialização agendada, duração inválida). Veja [Estratégias de adiamento](Estrategias-de-Adiamento). |
| 1303 | RestartScheduledByUser | Informação | Arquivo e Log de Eventos | O usuário agendou a reinicialização para um horário anterior ao prazo. |
| 1304 | ScheduleCancelled | Informação | Arquivo e Log de Eventos | O agendamento foi cancelado. Ou um usuário cancelou, ou o prazo agora vem antes do horário escolhido, porque a política mudou ou uma atualização do Windows aguarda reinicialização: os lembretes normais voltam. Ou a política agora ativa a auditoria ou desativa o produto: nesse caso nada mais é mostrado. |

## Exceções (1400 a 1499)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1400 | ExceptionApplied | Informação | Arquivo e Log de Eventos | Uma exceção (apresentação, reunião, bateria etc.) segurou a contagem ou a reinicialização, com os motivos e o orçamento usado. Para o calendário, a proteção contra loop e a falta de usuário há, no log do serviço, a linha *The automatic restart waits*. |
| 1401 | ExceptionBudgetExhausted | Aviso | Arquivo e Log de Eventos | O orçamento `MaximumExceptionMinutes` acabou: as exceções passam a ser ignoradas. Veja [Exceções e adiamentos automáticos](Excecoes). |

## Prazo e contagem (1500 a 1599)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1500 | DeadlineReached | Aviso | Arquivo e Log de Eventos | A contagem final do prazo absoluto é devida, `FinalCountdownMinutes` antes dele. Um prazo antecipado pelo último adiamento não gera o 1500. Em auditoria, o evento vem no próprio prazo; a mensagem começa com `[Audit]` e informa que o dispositivo seria reiniciado em modo de imposição. |
| 1501 | CountdownStarted | Aviso ou Informação | Arquivo e Log de Eventos | Aviso: a contagem final começou. Informação: uma contagem que ninguém pôde ver é mostrada de novo por alguns minutos. |
| 1502 | CountdownCancelled | Informação | Arquivo e Log de Eventos | A contagem final terminou sem reinicialização. A mensagem diz o motivo: a reinicialização não é mais devida, a política não a permite mais, ou o calendário ou uma exceção a segura. |

## Reinicialização (1600 a 1699)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1600 | RestartRequested | Aviso ou Informação | Arquivo e Log de Eventos (mais uma entrada somente em arquivo) | O pedido de reinicialização foi criado (Aviso: "Restart requested...", com o motivo, o identificador, as opções e, se não foi um usuário quem pediu, a tentativa) e aceito pelo Windows (Informação: "accepted by Windows"). O serviço também grava, somente em arquivo, cada chamada e a resposta do Windows, por exemplo "sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted." |
| 1601 | RestartConfirmed | Informação | Arquivo e Log de Eventos | Um novo boot confirmou a reinicialização solicitada. |
| 1602 | RestartFailed | Erro | Arquivo e Log de Eventos (mais uma entrada somente em arquivo) | A reinicialização não ocorreu: o Windows recusou o pedido, ou não houve novo boot em 10 minutos (3 minutos quando o usuário pediu), por exemplo porque um aplicativo segurou a reinicialização. A mensagem diz se haverá nova tentativa. Se o Windows recusou, a entrada em arquivo tem cada chamada e o código de erro. O erro 1190 significa que outro programa ou usuário agendou um desligamento. O serviço espera até 24 horas por ele sem contar tentativas; depois a reinicialização toma o lugar dele. |
| 1603 | RebootLoopProtection | Erro | Arquivo e Log de Eventos | A proteção contra loop bloqueou novas reinicializações automáticas por 24 horas. |
| 1604 | RestartSkippedShutdownInProgress | Informação | Arquivo e Log de Eventos (e também somente em arquivo no envio) | A reinicialização não foi enviada porque o Windows já está desligando. |

## Estado e atualização (1700 a 1899)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1700 | StateRecovered | Aviso | Arquivo e Log de Eventos | O estado do ciclo estava corrompido e o motor se recuperou (o ciclo recomeça a partir do boot atual). Somente em arquivo: "estado restaurado do backup" (Aviso) e "estado não pôde ser salvo" (Erro), com o mesmo ID. |
| 1800 | ApplicationUpdated | Informação | Arquivo e Log de Eventos | A versão do produto mudou; o ciclo continua. Uma segunda entrada aparece quando reinicializações tinham falhado antes da atualização: elas são esquecidas, e os lembretes recomeçam com o aviso mínimo. Veja [Atualização e desinstalação](Atualizacao-e-Desinstalacao). |

## Boot (1900 a 1999)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 1900 | BootInconclusive | Aviso ou Informação | Arquivo e Log de Eventos | Aviso: as informações de boot não puderam ser lidas, e a reinicialização automática fica suspensa até que voltem a estar disponíveis. Informação: elas voltaram. |

## Comunicação com o agente e identidade visual (2000 a 2299)

| ID | Nome | Nível | Onde | Significado |
|---|---|---|---|---|
| 2000 | IpcRejected | Aviso | Somente arquivo | Uma conexão ou um comando do pipe foi recusado (por exemplo, chamador sem permissão para o comando), ou o serviço ficou ocupado por dez segundos. |
| 2100 | AgentLaunched | Informação | Somente arquivo | O agente foi iniciado em uma sessão de usuário (sessão, usuário e PID). |
| 2101 | AgentLaunchFailed | Erro ou Aviso | Somente arquivo; o último caso também no Log de Eventos | Erro: `RebootManager.UI.exe` não encontrado ("Run Repair.ps1"). Aviso: o agente não pôde ser iniciado em uma sessão. Aviso: nenhum agente responde durante a contagem final, e o próprio Windows mostra o horário da reinicialização. |
| 2200 | BrandingInvalid | Aviso | Somente arquivo | Uma imagem de identidade visual foi rejeitada ou não pôde ser atualizada; as imagens internas são usadas. Veja [Identidade visual](Identidade-Visual). |

## Um ciclo completo

O que dizem os eventos de um computador em que o usuário adia uma vez e depois o prazo final o reinicia. À esquerda está o uptime; os
lembretes repetidos foram omitidos. Os textos são em inglês em qualquer idioma do Windows.

```text
120:00  1200  Warning phase started at 120.0 h of uptime.
120:00  1201  Notification 1 (Normal) shown to CONTOSO\alice via toast.
145:00  1300  Snooze requested by CONTOSO\alice (default).
145:00  1301  Snooze 1 granted for 480 min.
167:45  1500  Deadline reached at 167.8 h of uptime (mode MandatoryRestart).
167:45  1501  Final countdown started (15 min).
168:00  1600  Restart requested: Maximum uptime deadline. Id 7d1b…; force applications: False; install updates: False; attempt 1.
168:00  1600  Restart 7d1b… accepted by Windows.
  0:01  1601  Restart request 7d1b… confirmed: new kernel session started at 2026-03-09T07:01:30.0000000Z.
  0:01  1010  Valid boot (ColdBootAfterRestart) at 2026-03-09T07:01:30.0000000Z. Previous cycle 55c0… closed; new cycle 9e42….
```

## Consultas úteis

```powershell
# Eventos de aviso e erro do produto nos últimos 7 dias
Get-WinEvent -FilterHashtable @{
    LogName = 'Application'; ProviderName = 'Jornada365-RebootManager'
    Level = 1,2,3; StartTime = (Get-Date).AddDays(-7)
} | Select-Object TimeCreated, Id, LevelDisplayName, Message
```

Níveis do Windows: 1 crítico, 2 erro, 3 aviso, 4 informação. O produto não grava eventos críticos.

## Eventos que merecem alerta

| Evento | Motivo |
|---|---|
| 1002 | Erro inesperado no serviço. |
| 1101 | Política inválida: nenhuma reinicialização automática. |
| 1602 e 1603 | Falha ou bloqueio de reinicialização. |
| 1700 | Estado recuperado; verifique o disco e o ciclo do dispositivo. |
| 1900 | Boot inconclusivo: reinicialização automática suspensa. |
| 2101 | Agente não encontrado, bloqueado ou sem resposta: execute `Repair.ps1` e confira outros softwares de segurança. |

Veja [Solução de problemas](Solucao-de-Problemas).

## Veja também

* [Registros de log](Registros-de-Log)
* [Como funciona o ciclo](Como-Funciona-o-Ciclo)
