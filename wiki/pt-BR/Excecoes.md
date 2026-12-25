# Exceções e adiamentos automáticos

English: [Exceptions and Deferrals](Exceptions-and-Deferrals)

As exceções seguram a contagem final e a reinicialização automática enquanto uma condição do usuário ou do dispositivo existir, dentro de um **orçamento por ciclo**. Elas seguram a reinicialização que vem depois do último adiamento; no prazo absoluto ela vem de qualquer forma, a menos que você defina `DeadlinePrecedence = 1`. Esta página lista cada exceção, como ela é detectada e como o orçamento funciona. Todas dependem de reinicialização automática: em auditoria e em somente notificar não há reinicialização para segurar.

## Orçamento de exceção

`MaximumExceptionMinutes` (*Configurar a Duração Máxima de Exceção*, padrão 120, faixa 0 a 1440) é o tempo total, **por ciclo**, em que as exceções podem adiar a contagem final. Esgotado o orçamento, as exceções são ignoradas (evento 1401) e a reinicialização segue. O valor `0` desativa todas as exceções.

Cada vez que uma exceção segura a reinicialização, o serviço registra o evento 1400 com os motivos e o tempo usado. Enquanto há exceção, o serviço reavalia a cada 5 minutos.

O tempo em que outra coisa segura a reinicialização não conta: o calendário, a falta de um usuário (`NoUserBehavior` = 1) ou a proteção contra loop.

## Exceções disponíveis

| Exceção | Política | Padrão | Como é detectada |
|---|---|---|---|
| Apresentação | `DeferDuringPresentation` | Habilitado | O agente do usuário consulta `SHQueryUserNotificationState` e reporta o modo de apresentação ao serviço. |
| Tela cheia | `DeferDuringFullScreen` | Desabilitado | `SHQueryUserNotificationState` indica aplicativo ocupado ou Direct3D em tela cheia. |
| Reunião | `DeferDuringMeetings` | Habilitado | Heurística: um aplicativo de reunião conhecido usando o microfone agora. Veja abaixo. |
| Área de Trabalho Remota | `DeferDuringRdp` | Desabilitado | O serviço detecta uma sessão remota ativa pelo protocolo WTS. |
| Bateria | `DeferOnBattery` | Desabilitado | `GetSystemPowerStatus`: o dispositivo está na bateria. |
| Bateria baixa | `MinimumBatteryPercent` | 20 | Na bateria abaixo deste percentual (usado quando *Adiar Quando em Bateria* está desabilitada). `0` desliga a verificação. |
| Aplicativos críticos | `DeferDuringCriticalApps` e `CriticalProcesses` | Desabilitado | Nomes de processo em execução em qualquer sessão, enumerados pelo serviço. |
| Sessão bloqueada | `LockedSessionBehavior` | `1` = DeferWhileLocked | Todas as sessões com usuário estão bloqueadas. Com `0` (ContinueCountdown) a contagem termina mesmo bloqueada. |
| Vários usuários | `SharedDeviceBehavior = 2` | `0` | Mais de um usuário conectado. Veja [Dispositivos compartilhados](Dispositivos-Compartilhados). |
| Windows Installer ocupado | (sem política própria) | Sempre ativa | O mutex `Global\_MSIExecute` está em uso, isto é, uma instalação em andamento. |

Os motivos aparecem como `Presentation`, `FullScreen`, `Meeting`, `RemoteDesktop`, `OnBattery`, `LowBattery`, `CriticalApplication:<nome>`, `SessionLocked`, `MultipleUsers` e `WindowsInstaller` na linha *Deferral* do `status` (`Exception:<lista>`).

### Detalhes da detecção

* **Reunião é heurística.** O agente verifica, em `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone`, se um aplicativo cujo nome contém `teams`, `zoom`, `webex`, `ciscocollabhost`, `atmgr`, `msteams` ou `ms-teams` está usando o microfone agora (`LastUsedTimeStop = 0`). Outros aplicativos ou uma reunião sem uso do microfone **não são detectados**. Nenhum conteúdo, título de janela, áudio ou vídeo é lido.
* **Foco e Não Incomodar** não são detectáveis por API suportada.
* **Aplicativos críticos:** informe apenas nomes de processo, com ou sem `.exe`, separados por vírgula. Caminhos e curingas são rejeitados e tornam a política inválida. Exemplo: `CriticalProcesses = "obs64,sapgui"`.
* O agente só lê os sinais de apresentação, tela cheia e microfone que a sua política usa: com a exceção desligada, o sinal nem é consultado.
* Os sinais do agente têm validade de 3 minutos no serviço; se o agente deixa de reportar, a exceção expira.

## O que as exceções não fazem

* Não impedem reinicializações do Windows Update, do Intune ou do Configuration Manager.
* Não adiam além do orçamento: o `MaximumExceptionMinutes` é um teto por ciclo, não por ocorrência.
* Não são aplicadas a um prazo absoluto quando `DeadlinePrecedence = DeadlineWins` (padrão). Com `WindowsAndExceptionsFirst`, a contagem aguarda o fim das exceções, ainda limitada pelo orçamento. Veja [Prazos e contagem final](Prazos-e-Contagem-Final).
* Não alteram o texto do lembrete, exceto pela nota "Reinicialização automática em espera: {motivo}" exibida quando há reinicialização automática em espera.

## Lembretes durante apresentações e reuniões

Separadamente do orçamento, o agente **segura a exibição** de um lembrete novo enquanto apresentação, tela cheia ou reunião estiverem ativas (conforme as políticas de exceção correspondentes), desde que o estágio seja inferior a Critical. Lembretes críticos e a contagem final são sempre exibidos. O lembrete retido aparece quando o sinal muda. Veja [Notificações](Notificacoes).

## Exemplo

Perfil com exceções restritas, para uma frota que apresenta com frequência:

| Valor | Dado |
|---|---|
| `DeferDuringPresentation` | 1 |
| `DeferDuringMeetings` | 1 |
| `DeferOnBattery` | 0 |
| `MinimumBatteryPercent` | 30 |
| `MaximumExceptionMinutes` | 90 |

Valide antes de implantar: `RebootManager.Diagnostics.exe validate-policy --file <arquivo.json>` (veja [CLI de diagnóstico](CLI-de-Diagnostico)).

## Veja também

* [Referência de políticas](Referencia-de-Politicas)
* [Janelas de manutenção](Janelas-de-Manutencao)
* [IDs de evento](IDs-de-Evento) (1400 e 1401)
* [Limitações conhecidas](Limitacoes-Conhecidas)
