# Prazos e contagem final

English: [Deadlines and Final Countdown](Deadlines-and-Final-Countdown)

O **prazo final** é o momento da reinicialização automática. A **contagem final** é o aviso visível que o antecede. Esta página explica como o serviço calcula o prazo, quais pisos protegem o usuário e o que acontece quando o prazo chega com o dispositivo vencido, sem usuário ou durante uma exceção. A reinicialização automática só ocorre com `ManagementMode = Enforce`, `MandatoryRestart = 1` e `AuditMode = 0`; nos demais modos o prazo é apenas calculado e exibido.

## Definições

| Termo | Definição |
|---|---|
| Ciclo | Tempo desde o último boot válido, em relógio monotônico. |
| Limite do aviso | `WarningThresholdHours` (padrão 120 h). Começam os lembretes e os adiamentos. |
| Prazo | Último boot válido mais `MaximumUptimeHours` (padrão 168 h), ajustado pelos pisos abaixo. |
| Contagem final | `FinalCountdownMinutes` (padrão 15 min, faixa 5 a 240). Começa em *prazo menos contagem* ou quando os adiamentos se esgotam. |

`MaximumUptimeHours` precisa ser maior que `WarningThresholdHours`; do contrário a política é inválida.

## Pisos de proteção

O prazo nunca é anterior a nenhum destes limites, de modo que um usuário que acabou de conhecer o produto não é reiniciado sem aviso:

| Piso | Política | Padrão | Regra |
|---|---|---|---|
| Aviso mínimo | `MinimumNoticeHours` | 4 | O prazo é, no mínimo, a primeira notificação do ciclo mais o maior valor entre o aviso mínimo e a contagem final. |
| Carência da primeira instalação | `FirstInstallGraceHours` | 24 | Após a instalação (ou a recuperação do estado), a reinicialização automática só ocorre depois deste tempo. |
| Carência pós-retorno | `PostResumeGraceMinutes` | 30 | Após retorno de suspensão ou hibernação, a contagem não termina antes deste tempo. |
| Carência pós-logon | `PostLogonGraceMinutes` | 30 | Após o logon de um usuário, a contagem não termina antes deste tempo. |

As carências pós-retorno e pós-logon podem estender o prazo **no máximo três vezes por ciclo**, para que suspensões ou logons repetidos não adiem para sempre. Cada aplicação registra o evento 1014.

## Dispositivo vencido

Quando o dispositivo é notificado pela primeira vez já perto ou depois do prazo (por exemplo, depois de ficar desligado ou logo após a instalação), `OverdueBehavior` decide:

| Valor | Nome | Comportamento |
|---|---|---|
| 0 (padrão) | `GraceThenCountdown` | Concede o aviso mínimo, com os adiamentos restantes, e então inicia a contagem. |
| 1 | `FinalCountdownAfterGrace` | Aguarda a carência pós-logon ou pós-retorno e inicia a contagem final, sem oferecer adiamentos. |

## Quando a contagem começa e termina

1. **Início.** A contagem começa quando o ciclo atinge *prazo menos contagem*, ou quando os adiamentos se esgotam e o último termina. Nesse momento o serviço verifica as condições de espera descritas abaixo; se nenhuma se aplica e há usuário conectado, o estado passa a `FinalWarning` e o evento 1501 é registrado.
2. **Durante.** A contagem é exibida sempre na janela de lembrete (a contagem final não depende só de toast). Não pode ser adiada. O usuário pode reiniciar antes. Uma contagem que correu com o dispositivo suspenso ou sem ninguém conectado não avisou ninguém: ela é mostrada de novo por pelo menos cinco minutos.
3. **Fim.** O serviço verifica de novo as condições de espera. Se alguma se aplica, a contagem é cancelada (evento 1502) e o estado fica `DeferredByException`. Caso contrário, o pedido de reinicialização é criado (evento 1600), o serviço relê a política e envia o pedido. Veja [Modos de reinicialização](Modos-de-Reinicializacao).

Quando o prazo chega sem usuário conectado:

| `NoUserBehavior` | Comportamento |
|---|---|
| `0` RestartAtDeadline (padrão) | Reinicia no prazo, sem contagem (não há quem avisar), respeitando as janelas de manutenção. |
| `1` WaitForUser | Mantém o dispositivo até um usuário entrar; então aplica a carência pós-logon e a contagem. |

## Condições que seguram a reinicialização

| Condição | Observação |
|---|---|
| Proteção contra loop de reinicialização | Sempre se aplica. Veja [Modos de reinicialização](Modos-de-Reinicializacao). |
| Windows já está desligando | Nada é enviado (evento 1604). |
| Sem usuário e `NoUserBehavior = WaitForUser` | Aguarda o logon. |
| Calendário de manutenção (janela, horário ativo, fim de semana) | Veja [Janelas de manutenção](Janelas-de-Manutencao). |
| Exceções (apresentação, reunião, bateria, RDP e outras) | Veja [Exceções e adiamentos automáticos](Excecoes). Limitadas por `MaximumExceptionMinutes`. |

### Precedência do prazo

`DeadlinePrecedence` decide o que prevalece quando o prazo absoluto chega:

| Valor | Nome | Efeito |
|---|---|---|
| 0 (padrão) | `DeadlineWins` | No prazo absoluto a contagem começa mesmo fora das janelas, do horário ativo ou com exceções. |
| 1 | `WindowsAndExceptionsFirst` | A contagem aguarda um horário permitido e o fim das exceções (estas continuam limitadas pelo orçamento de exceção). |

`DeadlineWins` só tem efeito a partir do prazo absoluto. Quando a contagem começa antes do prazo porque os adiamentos se esgotaram, as janelas, o horário ativo e as exceções ainda se aplicam. Proteção contra loop, desligamento em curso e espera por usuário valem em qualquer caso.

## Reinicialização agendada pelo usuário

Com `AllowUserScheduledRestart = 1` (padrão), a janela mostra **Agendar**. O usuário escolhe um horário pelo menos 15 minutos à frente e não depois do prazo.

* Agendar não consome adiamento e não move o prazo.
* A contagem final corre antes do horário escolhido e a reinicialização acontece nesse horário.
* Até a reinicialização começar, o usuário pode cancelar o agendamento na janela de lembrete (evento 1304). Os lembretes normais voltam.
* É uma escolha do próprio usuário: o calendário e as exceções não a adiam.

## Falha de reinicialização

Sem confirmação por um novo boot de kernel em 10 minutos (3 minutos quando o usuário pediu), a tentativa conta como falha (evento 1602), o lembrete informa isso e o ciclo segue:

* `RestartRetryLimit` (padrão 3): número de novas tentativas automáticas além da primeira. No modo Graceful há uma única tentativa.
* `RestartRetryCooldownMinutes` (padrão 30): espera antes de uma nova contagem.
* Esgotadas as tentativas, a reinicialização automática fica suspensa no ciclo, o estado é `RestartPending` e os lembretes críticos continuam. A suspensão termina antes quando a política permite mais tentativas ou muda o modo efetivo, e depois de uma atualização do produto.
* Se outro programa agendou um desligamento, o Windows recusa qualquer pedido até lá (erro 1190). Uma nova contagem vem depois do intervalo, e isso não conta como tentativa.

## Quando a política muda durante a contagem

O serviço lê a política antes de cada decisão e passa a usar uma alterada assim que ela fica dez segundos sem mudar, porque o Intune e a Política de Grupo gravam valor por valor. Até lá, nenhuma reinicialização automática começa. Se a política então der mais tempo ou não permitir mais a reinicialização, a contagem termina sem reiniciar (evento 1502). Uma reinicialização agendada pelo usuário continua.

## Escolhendo os valores

| Objetivo | Sugestão |
|---|---|
| Começar sem risco | Deixe o padrão (auditoria). Veja [Estratégia de implantação](Estrategia-de-Implantacao). |
| Dar mais folga ao usuário | Aumente `WarningThresholdHours` e a sequência de adiamento, como no perfil Relaxed. |
| Frota crítica | Reduza prazo e adiamentos, como no perfil Critical. |
| Evitar perda de trabalho | Use contagem final de pelo menos 10 minutos; o validador avisa quando `RestartBehavior = ForceAppsAfterCountdown` e a contagem é menor que 10 min. |

Veja [Perfis de referência](Perfis-de-Referencia) e [Referência de políticas](Referencia-de-Politicas).

## Veja também

* [Como funciona o ciclo](Como-Funciona-o-Ciclo)
* [Estratégias de adiamento](Estrategias-de-Adiamento)
* [IDs de evento](IDs-de-Evento) (1500 a 1502 e 1600 a 1604)
