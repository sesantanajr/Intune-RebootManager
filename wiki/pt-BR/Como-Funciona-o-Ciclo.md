# Como funciona o ciclo de reinicialização

English: [How the Restart Cycle Works](How-the-Restart-Cycle-Works)

Um **ciclo** começa em cada boot válido e termina no próximo. Esta página mostra as fases do ciclo, a máquina de estados do serviço e como cada decisão aparece no status e nos logs.

## Visão do ciclo

```mermaid
stateDiagram-v2
  [*] --> Monitoring
  Monitoring --> Warning: limite de aviso
  Warning --> Snoozed: usuário adia
  Snoozed --> Warning: adiamento termina
  Warning --> FinalWarning: prazo menos contagem, ou adiamentos esgotados
  Warning --> DeferredByException: contagem devida, calendário ou exceção segura
  Warning --> RestartPending: contagem devida, ninguém conectado
  DeferredByException --> FinalWarning: permitido de novo, nova contagem
  FinalWarning --> DeferredByException: fim da contagem, calendário ou exceção segura
  FinalWarning --> RestartInitiated: fim da contagem
  RestartPending --> RestartInitiated: prazo, ninguém conectado
  RestartPending --> FinalWarning: fim do intervalo, nova contagem
  RestartInitiated --> RestartPending: sem confirmação em 10 min
  RestartInitiated --> Warning: sem confirmação em 3 min, pedido do usuário
  RestartInitiated --> Monitoring: novo boot de kernel confirmado
  Monitoring --> AuditOnly: modo de auditoria
  Monitoring --> PolicyError: política inválida
  Monitoring --> Disabled: Enabled = 0
```

## Fases

| Fase | O que acontece | Configuração principal |
|---|---|---|
| 1. Boot válido | O serviço registra o último boot válido e abre um ciclo novo; o que resta da carência da primeira instalação continua. Veja [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup). | `BootValidationMode`, `AcceptFullShutdown`, `AcceptHybridShutdown` |
| 2. Monitoramento | O serviço avalia o ciclo, sem mostrar nada ao usuário. | `EvaluationIntervalMinutes` (padrão 15) |
| 3. Aviso | A partir do limite de aviso, o usuário recebe lembretes e pode adiar. Com fins de semana sem lembretes, o primeiro vem na segunda-feira. | `WarningThresholdHours` (padrão 120) |
| 4. Contagem final | Começa `FinalCountdownMinutes` antes do prazo: no tempo máximo ligado menos a contagem, ou antes disso, quando os adiamentos se esgotam e o último termina. É sempre exibida na janela. | `MaximumUptimeHours` (168), `FinalCountdownMinutes` (15) |
| 5. Reinicialização | Só em modo de reinicialização automática, e só se a política ainda permitir. O serviço envia o pedido. | `ManagementMode`, `MandatoryRestart`, `AuditMode`, `RestartBehavior` |
| 6. Confirmação | Um novo boot de kernel confirma. Sem ele em 10 minutos (3 minutos quando o usuário pediu), a tentativa falha e o usuário é informado. | `RestartRetryLimit` (3), `RestartRetryCooldownMinutes` (30) |

O tempo do ciclo é medido com relógio monotônico: mudanças de relógio, fuso ou horário de verão não movem prazos. Suspensão, hibernação, logoff, bloqueio e troca de usuário não zeram o ciclo.

## Estados

| Estado | Significado |
|---|---|
| `Disabled` | `Enabled = 0`. Sem notificações, contagem ou reinicialização; uma contagem em andamento é cancelada. |
| `Monitoring` | Abaixo do limite de aviso. |
| `Warning` | Acima do limite de aviso; lembretes ativos e nenhum adiamento em curso. |
| `Snoozed` | Um adiamento está em curso. |
| `DeferredByException` | A reinicialização automática está em espera por uma exceção, pelo calendário de manutenção, por proteção contra loop ou por falta de usuário (quando configurado para esperar). O motivo aparece na linha *Deferral* do `status`. |
| `FinalWarning` | A contagem final está em andamento. |
| `RestartPending` | A reinicialização automática está suspensa (limite de tentativas ou intervalo após falha), não pôde ser criada (proteção contra loop) ou espera os últimos minutos até o prazo sem ninguém conectado. Lembretes críticos continuam. |
| `RestartInitiated` | O pedido foi enviado; aguarda a confirmação por novo boot. |
| `PolicyError` | A política atual é inválida: os lembretes continuam com a última válida, e não há reinicialização automática. |
| `AuditOnly` | Modo de auditoria: tudo é calculado e registrado, nada é exibido ou reiniciado. Também uma política inválida em um dispositivo que nunca teve uma válida. |

Uma reinicialização confirmada e um arquivo de estado ilegível não são estados próprios: os eventos 1601 e 1700 os informam.

## Estágios visuais

O estágio define o título e a mensagem do lembrete. Os limites são configuráveis.

| Estágio | Quando | Título padrão (pt-BR) |
|---|---|---|
| Normal | Primeiros lembretes | "Reinicialização recomendada" |
| Warning | Algum adiamento já usado, ou faltam `WarningStageHours` (24 h) ou menos para o prazo | "Reinicie o computador" |
| Critical | Sem adiamentos, prazo próximo (`CriticalStageHours`, 4 h) ou prazo vencido | "Reinicialização obrigatória" |
| FinalCountdown | Contagem final em andamento | "O computador será reiniciado em breve" |

Veja [Notificações](Notificacoes) e [Variáveis de mensagem](Variaveis-de-Mensagem).

## Ações do usuário

| Ação | Regra |
|---|---|
| Lembrar mais tarde / Adiar | Disponível enquanto há adiamento. Cada adiamento é encurtado para não passar do prazo e nunca é concedido durante a contagem final. Veja [Estratégias de adiamento](Estrategias-de-Adiamento). |
| Agendar | O usuário escolhe um horário entre 15 minutos à frente e o prazo. A contagem final corre antes e a reinicialização acontece no horário escolhido. Não consome adiamento e nunca move o prazo. Depende de `AllowUserScheduledRestart` (padrão habilitado). |
| Cancelar o agendamento | Possível na janela de lembrete até a reinicialização começar (evento 1304). Os lembretes normais voltam. |
| Reiniciar agora | Disponível em qualquer modo interativo. Pede confirmação quando `ConfirmRestartNow` está habilitada (padrão) ou quando outras pessoas estão conectadas. |
| Fechar a janela | Nunca concede adiamento. O lembrete volta após `NotificationRepeatMinutes` (padrão 30). |

## O que nunca acontece

* Um adiamento não move o prazo absoluto, e nenhum adiamento é infinito.
* Uma contagem que ninguém pôde ver, porque o dispositivo dormia ou ninguém estava conectado, não termina em reinicialização: antes ela é mostrada de novo ([por quanto tempo](Prazos-e-Contagem-Final#quando-a-contagem-começa-e-termina)).
* A reinicialização não vem antes do horário que o lembrete mostra. Esse horário só pode ficar mais próximo com o último adiamento, com uma política nova ou com uma atualização do Windows que aguarda reinicialização (`PendingRestartNotification = 1`), e o lembrete mostra o novo horário na hora.
* Com política inválida, evidência de boot ilegível ou proteção contra loop ativa, nenhuma reinicialização automática é pedida.
* Uma política gravada só pela metade não causa reinicialização: uma alteração passa a valer depois de ficar dez segundos sem mudar, e até lá vale a anterior.
* Um erro inesperado não deixa o serviço parado: a avaliação é repetida depois de uma pausa crescente (evento 1002) e, depois de cinco falhas seguidas, o serviço termina para que o Windows o inicie de novo.

## Onde observar

| O que | Onde |
|---|---|
| Estado, modo, estágio, prazo | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` — veja [Status e relatórios](Status-e-Relatorios) |
| Os eventos de cada decisão | Log `J365-RebootManager-Service.log` e Log de Eventos — veja [Registros de log](Registros-de-Log) e [IDs de evento](IDs-de-Evento) |
| Comportamento sem tocar em dispositivos | `RebootManager.Diagnostics.exe simulate` — veja [Testes e simulação](Testes-e-Simulacao) |

## Veja também

* [Prazos e contagem final](Prazos-e-Contagem-Final)
* [Modos de reinicialização](Modos-de-Reinicializacao)
* [Exceções e adiamentos automáticos](Excecoes)
