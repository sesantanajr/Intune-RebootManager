# Dispositivos compartilhados e multiusuário

English: [Shared and Multi-User Devices](Shared-and-Multi-User-Devices)

Uma reinicialização encerra a sessão de todos. Esta página explica o que o produto faz quando várias pessoas usam um computador, ao mesmo tempo ou uma depois da outra, e quais configurações servem.

## Como funciona

| Tema | Comportamento |
|---|---|
| Ciclo | Um por computador. Tempo ligado, prazo, adiamentos e limite de exceções pertencem ao computador, não a uma pessoa |
| Lembretes | Todos os que estão conectados recebem, na própria sessão e no idioma do próprio Windows |
| Adiar, agendar | Quem recebe lembretes pode fazer, e vale para todos. Fechar ou ignorar um lembrete não muda nada para os outros, a menos que `IgnoredNotificationBehavior = 1` faça um lembrete ignorado gastar um adiamento |
| Reiniciar agora | Reinicia o computador para todos. Quando outras pessoas estão conectadas, a janela sempre pergunta antes e avisa que as sessões delas também terminam, mesmo com `ConfirmRestartNow` desligada |
| Contagem final | Visível em todas as sessões ao mesmo tempo |
| Logs e eventos | Cada notificação e cada ação é registrada com o nome da pessoa ([IDs de eventos](IDs-de-Evento)) |

## Configurações

| Configuração | Valores (o padrão primeiro) |
|---|---|
| `SharedDeviceBehavior` | **0** NotifyAllSessions: todos recebem lembretes. 1 NotifyConsoleOnly: só a pessoa diante da tela recebe lembretes e pode agir. 2 DeferWhileMultipleUsers: todos recebem lembretes, e a reinicialização automática espera enquanto houver mais de uma pessoa conectada |
| `LockedSessionBehavior` | **1** DeferWhileLocked: espera enquanto todas as sessões estiverem bloqueadas. 0 ContinueCountdown: não espera |
| `NoUserBehavior` | **0** RestartAtDeadline: sem ninguém conectado, reinicia no prazo, sem contagem. 1 WaitForUser: espera até alguém entrar; depois vêm a carência e a contagem |
| `DeferDuringRdp` | **0** Desligado. 1: espera enquanto houver uma sessão remota ativa |

DeferWhileMultipleUsers, DeferWhileLocked e DeferDuringRdp são exceções como as outras. Dois limites valem para elas:

* O limite `MaximumExceptionMinutes` (120 minutos por ciclo). Quando ele acaba, a reinicialização não espera mais.
* O prazo absoluto. Com `DeadlinePrecedence = 0` (padrão), ele não espera exceções nem janelas de manutenção; com `1`, espera ([Exceções](Excecoes)).

## O perfil SharedDevices

Um ciclo, três adiamentos, lembretes para todos e reinicialização só à noite. Todos os valores: [Perfis de referência](Perfis-de-Referencia).

| Valor | Dados |
|---|---|
| `MaximumUptimeHours`, `WarningThresholdHours` | 168, 120 |
| `SnoozeSequence`, `MaximumSnoozes` | `240,120,60`, 3 |
| `FinalCountdownMinutes` | 15 |
| `SharedDeviceBehavior` | 2 |
| `MaintenanceWindowEnabled`, `MaintenanceStartTime`, `MaintenanceEndTime` | 1, `22:00`, `05:00`, todos os dias |
| `DeadlinePrecedence` | 1 |
| `NoUserBehavior` | 0 |

Neste perfil a janela noturna vale mais que o prazo: um computador que fica desligado todas as noites nunca reinicia automaticamente, embora um desligamento completo conte como reinicialização. Acompanhe o estado de conformidade ([Status e relatórios](Status-e-Relatorios)).

Experimente o perfil em qualquer computador; nada é reiniciado. A simulação conhece uma só pessoa, então não mostra a espera por várias:

```powershell
.\RebootManager.Diagnostics.exe simulate --profile SharedDevices --days 14
```

## Qual configuração para qual computador

| Computador | Sugestão |
|---|---|
| Recepção, laboratório, sala de aula, turnos | SharedDevices, com uma janela em que ninguém trabalha |
| Quiosque que entra sozinho | Uma janela noturna e `NoUserBehavior = 0`. `FinalCountdownVisibility = 0` mantém a contagem na frente |
| Computador com troca rápida de usuário | SharedDevices, ou o padrão com poucos adiamentos: cada pessoa pode gastá-los no lugar das outras |
| Computador também usado a distância | `DeferDuringRdp = 1`. Não use NotifyConsoleOnly ali: quem trabalha a distância não receberia nenhum lembrete |

Use um grupo de **dispositivos** para os computadores compartilhados e dê a ele uma política própria ([Estratégia de implantação](Estrategia-de-Implantacao)). Avise as pessoas de que um adiamento e o *Reiniciar agora* valem para todos.

## O que o Windows faz com várias pessoas

O Windows recusa o pedido normal de reinicialização enquanto houver mais de uma pessoa conectada (erro 1191). O serviço usa então uma função mais antiga do Windows, sem essa verificação. Isso foi testado com duas pessoas conectadas ao mesmo tempo no Windows Server 2022 e 2025; o Windows 10 e o 11 com troca rápida de usuário não foram testados ([Validação](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

Essa função não consegue tomar o lugar de um desligamento que outra pessoa agendou, por exemplo com `shutdown.exe` (erro 1190). Com várias pessoas conectadas, só uma reinicialização que fecha os aplicativos à força (`RestartBehavior = 2`) consegue ([Limitações conhecidas](Limitacoes-Conhecidas)).

O produto não desconecta as pessoas nem salva o trabalho delas. O Windows pede aos aplicativos que se fechem, como em qualquer outra reinicialização ([Modos de reinicialização](Modos-de-Reinicializacao)).
