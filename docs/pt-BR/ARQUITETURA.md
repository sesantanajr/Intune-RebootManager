# Arquitetura

English: [ARCHITECTURE.md](../../ARCHITECTURE.md) (documento completo, com diagramas).

## Componentes

| Projeto | Destino | Papel |
|---|---|---|
| `RebootManager.Core` | `net10.0` | Catálogo, leitura e validação de políticas; máquina de estados (`RebootEngine`); cálculo de adiamento, prazo, calendário de manutenção, exceções e estágios; rastreamento de boot; gravação atômica do estado; log CMTrace; validação de identidade visual; modelos de mensagem; idiomas; simulador. Sem API do Windows: totalmente testável. |
| `RebootManager.IPC` | `net10.0` | Contratos, enquadramento, validação, limite de taxa, servidor e cliente do pipe. |
| `RebootManager.Service` | `net10.0-windows` | Serviço do Windows (LocalSystem): lê políticas, inspeciona eventos de boot, enumera sessões, inicia o agente por sessão, executa a reinicialização e publica o status. |
| `RebootManager.UI` | `net10.0-windows` (WPF) | Agente do usuário. Nunca roda na sessão 0 e nunca elevado. |
| `RebootManager.Diagnostics` | `net10.0-windows` | Ferramenta de linha de comando. Não consegue reiniciar o computador. |

A interface nunca roda como SYSTEM e o serviço nunca mostra interface. Todas as decisões de reinicialização são do serviço; o
agente apenas exibe e encaminha as escolhas do usuário.

## Políticas

`tools/policy_catalog.py` é a fonte única (101 políticas, 114 valores de registro). `tools/generate.py` gera o ADMX, os dois ADMLs,
o catálogo C#, a referência de políticas nos dois idiomas, os perfis e a matriz de rastreabilidade. O CI falha quando os arquivos
gerados estão desatualizados ou quando um valor de registro não é usado pelo código.

Em execução: leitura da visão de 64 bits da chave de políticas → normalização de tipos e faixas → validação semântica. Política
**válida** vira a última política válida (guardada no estado). Política **inválida** mantém a última válida para exibição, marca
`PolicyValid = false` e **nenhuma reinicialização automática** acontece até a correção.

## Modo efetivo (três chaves)

| Condição | Modo |
|---|---|
| `Enabled = 0` | Desativado |
| `AuditMode = 1`, `ManagementMode = AuditOnly` ou `SnoozeStrategy = AuditOnly` | Somente auditoria (apenas log) |
| `ManagementMode = NotifyOnly` ou `MandatoryRestart = 0` | Somente notificação (nunca reinicia) |
| Caso contrário, por `RestartBehavior` | Graceful, Mandatory (padrão) ou ForceAppsAfterCountdown |

Reinicialização automática exige **três configurações explícitas**: `ManagementMode = Enforce`, `MandatoryRestart = 1` e
`AuditMode = 0`. Os padrões nunca reiniciam um dispositivo.

## Relógio do ciclo

O relógio de parede não mede o ciclo. O serviço usa dois relógios monotônicos: `GetTickCount64` (inclui suspensão) e
`QueryUnbiasedInterruptTime` (exclui suspensão), conforme `UptimeCalculation`. Temporizadores são guardados em milissegundos do
ciclo, então mudar o relógio, o fuso ou o horário de verão nunca move um prazo.

## Validação de boot

Uma nova sessão de kernel é detectada quando o contador regride ou o último registro do dispositivo é anterior ao início do kernel
atual. O desligamento anterior é classificado pelo Log do Sistema: 1074 (reinício ou desligamento), 6008 (inesperado, aceito),
sem evidência (causa desconhecida, aceita) e Kernel-Boot 27 tipo 0x1 (boot com Fast Startup). Suspensão, retomada de hibernação,
logoff e troca de usuário nunca zeram o ciclo. O Fast Startup nunca é desativado. Evidência inconclusiva nunca pede reinicialização
automática.

## Máquina de estados

Disabled, Monitoring, Warning, Snoozed, DeferredByException, FinalWarning, RestartPending, RestartInitiated, RestartCompleted,
PolicyError, Recovery e AuditOnly. O diagrama está no [ARCHITECTURE.md](../../ARCHITECTURE.md#state-machine).

* O **prazo final** é o momento da reinicialização automática: último boot válido + `MaximumUptimeHours`.
* A **contagem final** começa em *prazo - contagem* ou quando os adiamentos acabam.
* Pisos protegem o usuário: aviso mínimo antes de reiniciar, carência após instalação, após retomada e após logon (no máximo três
  extensões por ciclo).
* Adiamentos nunca passam do prazo. Exceções têm orçamento por ciclo (`MaximumExceptionMinutes`).

## Execução da reinicialização

1. O motor cria um pedido de reinicialização.
2. Para reinicialização automática, o serviço **relê a política** e confirma; se não for mais permitido, cancela.
3. Se o Windows já estiver desligando, nada é enviado.
4. `InitiateShutdownW` com `SHUTDOWN_RESTART`; `SHUTDOWN_FORCE_OTHERS` somente em `ForceRestartAfterCountdown`;
   `SHUTDOWN_INSTALL_UPDATES` quando há atualizações pendentes e a coordenação está ligada.
5. A reinicialização só é **confirmada** por um novo boot de kernel; sem ele em 10 minutos, conta como falha (novas tentativas com
   limite e intervalo).
6. **Proteção contra loop**: seis reinicializações automáticas em 24 h, ou duas seguidas menos de 60 minutos após o boot, bloqueiam
   novas reinicializações automáticas por 24 h.

`AbortSystemShutdown` nunca é chamado: reinicializações do Windows Update, Intune e Configuration Manager nunca são canceladas.

## IPC, persistência e logs

* Pipe `\\.\pipe\Jornada365.RebootManager.v1` com `FirstPipeInstance`, ACL restrita, mensagens de até 64 KB, conjunto fechado de
  comandos, identidade obtida do handle do pipe e limite de taxa por processo.
* `state.json` gravado de forma atômica com backup, versão de esquema e SHA-256. Arquivo corrompido usa o backup; se ambos
  falharem, um novo ciclo começa com carência (nunca reinicialização inesperada).
* Logs CMTrace `J365-RebootManager-*.log` na pasta de logs do IME (com alternativa em `C:\ProgramData\Jornada365\RebootManager\Logs`),
  rotação por tamanho e retenção por idade; Log de Eventos de Aplicativo, origem `Jornada365-RebootManager`.
