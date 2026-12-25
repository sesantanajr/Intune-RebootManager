# Modos de reinicialização

English: [Restart Modes](Restart-Modes)

O modo efetivo resulta da combinação de seis políticas e define o que o produto pode fazer quando um dispositivo ultrapassa os limites. Esta página explica a trava de três chaves, cada modo, como a reinicialização é executada e quais proteções existem. **O padrão só audita.**

## A trava de três chaves

A reinicialização automática exige as três condições ao mesmo tempo:

| Chave | Valor de registro | Valor exigido |
|---|---|---|
| Selecionar o Modo de Gerenciamento | `ManagementMode` | `2` = Enforce |
| Habilitar Reinicialização Obrigatória | `MandatoryRestart` | `1` (habilitada) |
| Habilitar o Modo de Auditoria | `AuditMode` | `0` (desabilitado) |

Os padrões são `AuditMode = 1`, `ManagementMode = 1` (NotifyOnly) e `MandatoryRestart = 0`, que nunca reiniciam um dispositivo. Uma única configuração errada não reinicia a frota. `Enforce` sem `MandatoryRestart` se comporta como somente notificar e o validador registra um aviso.

## Como o modo é resolvido

A avaliação segue esta ordem; a primeira condição verdadeira vence.

| Ordem | Condição | Modo efetivo |
|---|---|---|
| 1 | `Enabled = 0` | Desativado |
| 2 | `AuditMode = 1`, ou `ManagementMode = 0` (AuditOnly), ou `SnoozeStrategy = 4` (AuditOnly) | Somente auditoria |
| 3 | `ManagementMode = 1` (NotifyOnly) ou `MandatoryRestart = 0` | Somente notificar |
| 4 | Caso contrário, por `RestartBehavior`: `0` Graceful, `1` Mandatory (padrão), `2` ForceAppsAfterCountdown | Reinicialização automática |

## Os modos

| Modo | Notificações | Reinicia sozinho? | Observações |
|---|---|---|---|
| Desativado | Não | Não | Parada de emergência para toda a frota. Uma contagem em andamento é cancelada (evento 1502) e nenhum agente é iniciado. |
| Somente auditoria | Não | Não | Calcula prazos e grava logs, eventos e status. Registra os marcos com o prefixo `[Audit]` (eventos 1200 e 1500). Nenhum agente é iniciado. |
| Somente notificar | Sim | Não | Mostra lembretes até o estágio crítico, com repetição; não há contagem final automática. O usuário ainda pode reiniciar agora ou agendar. |
| Graceful | Sim | Sim | Uma única tentativa aceita pelo Windows; aplicativos com trabalho não salvo podem bloquear. |
| Mandatory (padrão da reinicialização automática) | Sim | Sim | Como Graceful, mas tenta de novo após o intervalo, até `RestartRetryLimit`. Aplicativos podem bloquear. |
| ForceAppsAfterCountdown | Sim | Sim | Fecha os aplicativos mesmo com trabalho não salvo (`SHUTDOWN_FORCE_OTHERS`). **Risco de perda de dados**; precisa ser escolhido explicitamente. |

A mensagem crítica padrão muda conforme o modo. Em modo automático: "O computador será reiniciado automaticamente em {Deadline}. Salve seu trabalho e reinicie agora para escolher o momento." Em somente notificar: "O computador está com a reinicialização atrasada. Salve seu trabalho e reinicie assim que possível."

## Como a reinicialização é executada

1. O motor cria um pedido de reinicialização ao final da contagem (ou quando o usuário escolhe *Reiniciar agora*, ou no horário que o usuário agendou).
2. O serviço **lê a política** antes de cada decisão, também antes da que encerra a contagem. Se ela não permitir mais a reinicialização **automática** (removida, em auditoria ou inválida), a contagem termina sem reiniciar (evento 1502). Enquanto a política está sendo gravada, a reinicialização automática espera até que ela fique dez segundos sem mudar.
3. Se o Windows já estiver desligando, nada é enviado (evento 1604). Se outro programa ou usuário agendou um desligamento para mais tarde, o Windows recusa o serviço (erro 1190). O serviço espera até 24 horas por esse desligamento e tenta de novo com novas contagens, sem contar uma tentativa. Depois, o pedido dele toma o lugar daquele desligamento (`SHUTDOWN_GRACE_OVERRIDE`). Uma reinicialização pedida pelo usuário faz isso na hora. A exceção: há várias pessoas conectadas e os aplicativos não são fechados à força ([Limitações conhecidas](Limitacoes-Conhecidas)).
4. O serviço pede a reinicialização com `InitiateShutdownW` e período de espera 0, porque a contagem já ocorreu na interface. **Quem pede faz diferença:** o Windows recusa o pedido educado de um serviço enquanto há usuário conectado (erro 1191).
   * Graceful e Mandatory: o pedido é feito com o token do usuário conectado. O Windows pede aos aplicativos que fechem e eles podem se opor por causa de trabalho não salvo.
   * ForceAppsAfterCountdown, em reinicialização automática: o pedido é feito pelo serviço, com os sinalizadores que fecham todos os aplicativos.
   * Se o Windows ainda recusar, por exemplo porque há vários usuários conectados, o serviço usa `InitiateSystemShutdownExW`, que não tem essa verificação.
   * `ReopenAppsAfterRestart` (padrão 1) deixa o Windows reabrir os aplicativos que têm suporte a isso, depois que o usuário entra.
   * `SHUTDOWN_INSTALL_UPDATES` entra quando `CoordinateRestartRequests` e `DetectPendingRestart` estão habilitadas e há reinicialização pendente do Windows Update. Se o Windows rejeitar as opções (erro 87), a chamada é repetida sem elas.
5. A reinicialização só é **confirmada** por um novo boot de kernel (evento 1601). Sem ele em 10 minutos (3 minutos quando o usuário pediu), a tentativa conta como falha (evento 1602).

Cada chamada e a resposta do Windows ficam no `J365-RebootManager-Service.log` (IDs 1600 e 1602). Os eventos do log Aplicativo têm o motivo, as opções e o último erro.

Em Graceful e Mandatory, um aplicativo com trabalho não salvo pode segurar a reinicialização. O Windows mostra então a própria tela, *Este aplicativo está impedindo a reinicialização*, e a pessoa decide ali. Só ForceAppsAfterCountdown garante a reinicialização, ao preço do trabalho não salvo.

`AbortSystemShutdown` **nunca** é chamado. O produto não cancela reinicializações do Windows Update, do Intune ou do Configuration Manager e não desativa o Windows Update.

## Falhas e novas tentativas

| Política | Padrão | Efeito |
|---|---|---|
| `RestartRetryLimit` | 3 (faixa 0 a 10) | Novas tentativas automáticas em um ciclo, além da primeira. Em Graceful há uma única tentativa aceita pelo Windows; um pedido que ele recusou é repetido como no Mandatory. |
| `RestartRetryCooldownMinutes` | 30 (faixa 5 a 1440) | Espera depois de uma tentativa que não ocorreu, antes de nova contagem. |

Esgotadas as tentativas, o estado passa a `RestartPending`, a reinicialização automática fica suspensa até o próximo ciclo e os lembretes críticos continuam. A suspensão termina antes quando a política permite mais tentativas ou muda o modo efetivo, e depois de uma atualização do produto. Reinicializações iniciadas pelo usuário não consomem tentativas automáticas.

## Proteção contra loop de reinicialização

Depois de seis reinicializações automáticas em 24 horas, **ou** de duas seguidas a menos de 60 minutos do boot quando a próxima também seria tão cedo, as reinicializações automáticas esperam 24 horas. O evento 1603 (Erro) registra o bloqueio, a linha *Deferral* do `status` passa a mostrar `RebootLoopProtection` e o histórico guarda os últimos pedidos (máximo de 50 registros, com retenção de 7 dias).

## Comportamento do botão *Reiniciar agora*

* Disponível em qualquer modo interativo (somente notificar, Graceful, Mandatory e Force).
* Com `ConfirmRestartNow` habilitada (padrão), a janela pergunta "Reiniciar agora?" e avisa: "Salve seu trabalho antes. Os aplicativos abertos serão solicitados a fechar." Quando outras pessoas estão conectadas ao mesmo computador, a pergunta é sempre feita e avisa que as sessões delas também terminam.
* A reinicialização iniciada pelo usuário nunca usa o sinalizador de forçar aplicativos.

## O que o modo nunca faz

* Reiniciar com política inválida.
* Reiniciar dentro do modo de auditoria ou de somente notificar.
* Cancelar reinicializações de outras origens.

## Veja também

* [Prazos e contagem final](Prazos-e-Contagem-Final)
* [Estratégia de implantação](Estrategia-de-Implantacao)
* [Referência de políticas](Referencia-de-Politicas)
* [IDs de evento](IDs-de-Evento)
