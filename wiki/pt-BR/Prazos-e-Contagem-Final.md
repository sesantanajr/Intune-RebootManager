# Prazos e contagem final

English: [Deadlines and Final Countdown](Deadlines-and-Final-Countdown)

O **prazo final** é o momento da reinicialização automática e o horário que todo lembrete mostra. A **contagem final** é o aviso visível que o antecede. Esta página explica como o serviço calcula o prazo, quais pisos protegem o usuário e o que acontece quando o prazo chega com o dispositivo vencido, sem usuário ou durante uma exceção. A reinicialização automática só ocorre com `ManagementMode = Enforce`, `MandatoryRestart = 1` e `AuditMode = 0`; nos demais modos o prazo é apenas calculado, o usuário só o vê no modo somente notificar, e ele é sempre o prazo absoluto: adiamentos esgotados não o antecipam.

## Definições

| Termo | Definição |
|---|---|
| Ciclo | Tempo desde o último boot válido, em relógio monotônico. |
| Limite do aviso | `WarningThresholdHours` (padrão 120 h). Começam os lembretes e os adiamentos. |
| Prazo absoluto | Último boot válido mais `MaximumUptimeHours` (padrão 168 h, faixa 4 a 8760), ajustado pelos pisos abaixo. |
| Prazo final | **O momento da reinicialização automática e o horário que todo lembrete mostra.** É o prazo absoluto até o usuário usar o último adiamento. Então passa a ser o fim desse adiamento mais a contagem final, se isso for mais cedo. |
| Contagem final | `FinalCountdownMinutes` (padrão 15 min, faixa 5 a 240): a última fase, visível, antes do prazo. O dispositivo reinicia quando ela termina. |

`MaximumUptimeHours` precisa ser maior que `WarningThresholdHours`; do contrário a política é inválida.

## Pisos de proteção

O prazo nunca é anterior a nenhum destes limites, também quando os adiamentos se esgotaram. Assim, um usuário que acabou de conhecer o produto não é reiniciado sem aviso:

| Piso | Política | Padrão | Regra |
|---|---|---|---|
| Aviso mínimo | `MinimumNoticeHours` | 4 | O primeiro lembrete vem antes da reinicialização com, no mínimo, o maior valor entre este aviso e a contagem final. O tempo conta a partir do momento em que o primeiro lembrete é devido, também quando não há ninguém conectado ou uma reunião segura o lembrete; não em um fim de semana sem lembretes ([Janelas de manutenção](Janelas-de-Manutencao)), nem enquanto o usuário tem a reinicialização agendada. |
| Carência da primeira instalação | `FirstInstallGraceHours` | 24 | Após a instalação (ou a recuperação do estado), a reinicialização automática só ocorre depois deste tempo, também quando o dispositivo reinicia nesse meio-tempo. |
| Carência pós-retorno | `PostResumeGraceMinutes` | 30 | Após retorno de suspensão ou hibernação, não há reinicialização automática antes deste tempo. |
| Carência pós-logon | `PostLogonGraceMinutes` | 30 | Após o logon de um usuário, não há reinicialização automática antes deste tempo. |

As carências pós-retorno e pós-logon podem adiar a reinicialização **no máximo três vezes por ciclo** (evento 1014), para que suspensões ou logons repetidos não adiem para sempre. Um retorno e o logon nos cinco minutos seguintes são uma volta só e contam uma vez; vale o maior dos dois tempos. Uma volta que não adia a reinicialização não conta.

### Quando os lembretes recomeçam

O aviso mínimo é uma promessa a quem foi avisado de que o dispositivo reinicia sozinho. Por isso os lembretes do ciclo recomeçam, com todos os adiamentos e o aviso mínimo inteiro, quando:

* a política passa a reiniciar os dispositivos sozinha depois de um período em que só mostrava lembretes (somente notificação ou `MandatoryRestart = 0`). O evento 1103 informa isso. Depois do modo de auditoria ou de `Enabled = 0`, o primeiro lembrete inicia o aviso da mesma forma;
* o tempo ligado volta a ficar abaixo do limite do aviso, porque a política dá mais tempo ou porque a atualização do Windows que antecipou o ciclo não aguarda mais uma reinicialização;
* uma atualização do produto encontra um ciclo em que a versão anterior não conseguiu reiniciar o dispositivo.

## Dispositivo vencido

Quando o primeiro lembrete vem no momento em que a contagem já deveria ter começado, ou depois dele (por exemplo, depois de uma suspensão longa ou logo após a instalação), `OverdueBehavior` decide:

| Valor | Nome | Comportamento |
|---|---|---|
| 0 (padrão) | `GraceThenCountdown` | Vale o aviso mínimo, com os adiamentos restantes, encurtados para terminar antes da contagem. A contagem é a última parte desse tempo. |
| 1 | `FinalCountdownAfterGrace` | Não oferece adiamentos. A reinicialização vem depois da carência pós-logon ou da contagem final, o que for maior, contada do primeiro lembrete. A contagem é a última parte desse tempo. |

Se depois a política der mais tempo ao dispositivo, ele deixa de estar vencido e os adiamentos voltam.

## Quando a contagem começa e termina

1. **Início.** A contagem começa `FinalCountdownMinutes` antes do prazo final: quando o ciclo atinge o prazo absoluto menos a contagem, ou quando os adiamentos se esgotam e o último termina. No perfil Balanced, com um usuário que sempre adia, isso ocorre por volta de 135,5 h, bem antes das 168 h do prazo absoluto. Nesse momento o serviço verifica as condições de espera descritas abaixo; se nenhuma se aplica e há usuário conectado, o estado passa a `FinalWarning` e o evento 1501 é registrado.
2. **Durante.** A contagem é exibida sempre na janela de lembrete (a contagem final não depende só de toast). Não pode ser adiada. O usuário pode reiniciar antes. Uma contagem que correu com o dispositivo suspenso ou sem ninguém conectado não avisou ninguém: ela é mostrada de novo por pelo menos cinco minutos. Isso vale por uma hora de uso depois da primeira dessas prorrogações. Depois, quem volta recebe um minuto, para que um dispositivo interrompido muitas vezes reinicie no fim.
3. **Fim.** O serviço verifica de novo as condições de espera. Se alguma se aplica, a contagem é cancelada (evento 1502), o estado fica `DeferredByException`, e a linha *Deferral* do `status` e o log do serviço dizem o motivo. Caso contrário, o pedido de reinicialização é criado (evento 1600) e enviado ao Windows; a política já foi lida antes dessa decisão. Veja [Modos de reinicialização](Modos-de-Reinicializacao).

Quando o prazo chega sem usuário conectado:

| `NoUserBehavior` | Comportamento |
|---|---|
| `0` RestartAtDeadline (padrão) | Reinicia no prazo, sem contagem (não há quem avisar). Quem se conecta antes disso ainda recebe uma. O calendário e as exceções se aplicam, a menos que o prazo absoluto prevaleça. |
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

Com `AllowUserScheduledRestart = 1` (padrão), a janela mostra **Agendar**. O usuário escolhe um horário pelo menos 15 minutos à frente e não depois do prazo que o lembrete mostra.

* Agendar não consome adiamento e não move o prazo. Até a contagem não há mais lembretes nem o que adiar.
* A contagem final corre antes do horário escolhido e a reinicialização acontece nesse horário.
* Até a reinicialização começar, o usuário pode cancelar o agendamento na janela de lembrete (evento 1304). Os lembretes normais voltam, e um adiamento que ainda corria continua.
* É uma escolha do próprio usuário: o calendário e as exceções não a adiam.
* Se o prazo passar a vir antes do horário escolhido, porque a política mudou ou porque uma atualização pendente do Windows antecipou o ciclo, o serviço cancela o agendamento (evento 1304) e lembra o usuário na hora.
* Se um aplicativo segurar o **Reiniciar agora** durante a contagem de uma reinicialização agendada, essa contagem continua.
* O horário escolhido sobrevive a uma atualização do produto e a um desligamento que a política não aceita como reinicialização ([Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)).

## Falha de reinicialização

Sem confirmação por um novo boot de kernel em 10 minutos (3 minutos quando o usuário pediu), a tentativa conta como falha (evento 1602), o lembrete informa isso e o ciclo segue:

* `RestartRetryLimit` (padrão 3): número de novas tentativas automáticas além da primeira. No modo Graceful há uma única tentativa aceita pelo Windows; um pedido que o Windows recusou é repetido como no Mandatory.
* `RestartRetryCooldownMinutes` (padrão 30): espera antes de uma nova contagem.
* Esgotadas as tentativas, a reinicialização automática fica suspensa no ciclo, o estado é `RestartPending` e os lembretes críticos continuam. A suspensão termina antes quando a política permite mais tentativas ou muda o modo efetivo, e depois de uma atualização do produto.
* Se outro programa ou usuário agendou um desligamento, o Windows recusa os pedidos do serviço (erro 1190). O serviço espera por esse desligamento: uma nova contagem vem depois do intervalo, e a recusa não conta como tentativa. Se ele não acontecer em **24 horas** a partir da primeira recusa, a próxima reinicialização automática toma o lugar dele. Uma reinicialização pedida pelo usuário toma o lugar na hora. Para dispositivos com várias pessoas conectadas, veja [Limitações conhecidas](Limitacoes-Conhecidas).

## Quando a política muda durante a contagem

O serviço lê a política antes de cada decisão e passa a usar uma alterada assim que ela fica dez segundos sem mudar, porque o Intune e a Política de Grupo gravam valor por valor. Até lá, nenhuma reinicialização automática começa. Se a política então der mais tempo ou não permitir mais a reinicialização, a contagem termina sem reiniciar (evento 1502). Uma reinicialização agendada pelo usuário continua, a menos que a política agora ative a auditoria ou desative o produto: nesse caso ela é cancelada (evento 1304).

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
