# Arquitetura

English: [Architecture](Architecture)

Esta página descreve os componentes do Reboot Manager, como a política é carregada, como o estado é guardado e como serviço e agente conversam. O documento completo do repositório, com mais diagramas, está em [ARCHITECTURE.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/ARCHITECTURE.md) e em [docs/pt-BR/ARQUITETURA.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/ARQUITETURA.md).

## Componentes

```mermaid
flowchart LR
  subgraph Admin["Administração"]
    Intune["Intune: ADMX, app Win32,\nRemediations, Custom Compliance"]
    GPO["Group Policy"]
  end
  Reg[("HKLM\\SOFTWARE\\Policies\\\nJornada365\\RebootManager")]
  subgraph S0["Sessão 0 (LocalSystem)"]
    Svc["RebootManager.Service.exe"]
    State[("ProgramData\\...\\State\\state.json")]
    Status[("HKLM\\SOFTWARE\\Jornada365\\\nRebootManager\\Status")]
  end
  subgraph S1["Sessões de usuário"]
    UI["RebootManager.UI.exe --agent"]
  end
  Diag["RebootManager.Diagnostics.exe"]
  Intune --> Reg
  GPO --> Reg
  Reg -->|RegNotifyChangeKeyValue| Svc
  Svc <--> State
  Svc --> Status
  Svc -->|CreateProcessAsUser| UI
  UI <-->|pipe nomeado| Svc
  Diag <-->|pipe nomeado| Svc
  Status --> Intune
```

| Projeto | Destino | Papel |
|---|---|---|
| `RebootManager.Core` | `net10.0` | Catálogo, leitura e validação de políticas; máquina de estados (`RebootEngine`); cálculos de adiamento, prazo, calendário de manutenção, exceções e estágios; rastreamento de boot; gravação atômica do estado; log CMTrace; identidade visual; modelos de mensagem; idiomas; simulador. Sem API do Windows, portanto testável em qualquer plataforma. |
| `RebootManager.IPC` | `net10.0` | Contratos, enquadramento, validação, limite de taxa, servidor e cliente do pipe. |
| `RebootManager.Service` | `net10.0-windows` | Serviço do Windows (LocalSystem): lê políticas, inspeciona eventos de boot, enumera sessões, inicia o agente por sessão, executa a reinicialização e publica o status. |
| `RebootManager.UI` | `net10.0-windows` (WPF) | Agente do usuário. Nunca roda na sessão 0 e nunca elevado. |
| `RebootManager.Diagnostics` | `net10.0-windows` | Ferramenta de linha de comando. Não consegue reiniciar o computador. |

A interface nunca roda como SYSTEM e o serviço nunca mostra interface (os serviços interativos do Windows não são usados). Todas as decisões de reinicialização são do serviço; o agente apenas exibe e encaminha as escolhas do usuário.

## Pipeline de política

`tools/policy_catalog.py` é a fonte única: 101 políticas e 114 valores de registro. `tools/generate.py` gera o ADMX, os dois ADMLs, o catálogo C#, a referência de políticas nos dois idiomas, os perfis de referência e a matriz de rastreabilidade. O CI falha quando os arquivos gerados estão desatualizados ou quando um valor de registro não é usado pelo código.

Em execução:

1. A visão de 64 bits da chave de políticas é lida; variáveis de ambiente nunca são expandidas.
2. Os tipos e as faixas são normalizados. Números gravados como `REG_SZ` são aceitos. Valor desconhecido gera aviso e é ignorado; valor com tipo errado ou fora da faixa torna a política **inválida**.
3. A validação semântica confere regras entre campos (limite de aviso menor que o uptime máximo, sequência de adiamento decrescente, dias, horários, cores, URLs, locais de imagem, nomes de processo).
4. Política **válida** vira a última política válida (guardada no estado). Política **inválida** mantém a última válida para exibição, marca `PolicyValid = 0` e **nenhuma reinicialização automática** acontece até a correção.

O serviço observa a chave com `RegNotifyChangeKeyValue` e reavalia ao detectar mudança. Veja [Referência do registro](Referencia-do-Registro).

## Modo efetivo

Quatro chaves de política definem o modo. Veja [Modos de reinicialização](Modos-de-Reinicializacao).

| Condição | Modo |
|---|---|
| `Enabled = 0` | Desativado |
| `AuditMode = 1`, `ManagementMode = AuditOnly` ou `SnoozeStrategy = AuditOnly` | Somente auditoria |
| `ManagementMode = NotifyOnly` ou `MandatoryRestart = 0` | Somente notificar |
| Caso contrário, por `RestartBehavior` | Graceful, Mandatory (padrão) ou ForceAppsAfterCountdown |

## Relógio do ciclo

O relógio de parede não mede o ciclo. O serviço usa dois relógios monotônicos: `GetTickCount64` (inclui suspensão e hibernação) e `QueryUnbiasedInterruptTime` (exclui), conforme `UptimeCalculation`. Temporizadores são guardados em milissegundos do ciclo, então mudar o relógio, o fuso ou o horário de verão não move um prazo. Valores de data e hora são derivados só para exibição e para o calendário de manutenção.

## Sessões e agente

* O serviço enumera as sessões (WTS) e inicia `RebootManager.UI.exe` em cada sessão elegível com `WTSQueryUserToken` e `CreateProcessAsUser`, usando o token do próprio usuário.
* O agente só é necessário quando há um estágio de lembrete ativo (ou uma reinicialização agendada) e o modo é interativo. Em auditoria, desativado ou com política inválida, nenhum agente é iniciado.
* Uma instância por sessão (mutex `Local\Jornada365.RebootManager.Agent`). Se o agente sair enquanto um lembrete é devido, o serviço o inicia de novo (com intervalo mínimo de 2 minutos por sessão).
* Com `SharedDeviceBehavior = NotifyConsoleOnly`, só a sessão de console é elegível. Veja [Dispositivos compartilhados](Dispositivos-Compartilhados).

## Pipe nomeado

* Nome `\\.\pipe\Jornada365.RebootManager.v1`, criado com `FirstPipeInstance` para que outro processo não ocupe o nome.
* ACL: SYSTEM com controle total; Administradores e Usuários autenticados com leitura e escrita **sem** `CreateNewInstance`; REDE negada.
* Mensagens de até 64 KB (comprimento de 4 bytes little-endian e JSON UTF-8), tempo limite de E/S de 10 s, limite de taxa por processo (`IpcMaxRequestsPerMinute`, padrão 60).
* Conjunto fechado de comandos: `GetStatus`, `WaitForUpdate`, `Snooze`, `RestartNow`, `ScheduleRestart`, `ReportNotification`, `ReportSignals`, `Log`, `Reevaluate`. Nenhum comando aceita caminhos, linhas de comando ou scripts.
* A identidade do chamador vem do handle do pipe, nunca da mensagem. As ações exigem um usuário interativo em sessão diferente de zero e elegível; `Reevaluate` exige administrador ou SYSTEM. O cliente recusa um servidor que não esteja na sessão 0.

## Persistência

`C:\ProgramData\Jornada365\RebootManager` guarda `State` (`state.json`), `Cache`, `Assets`, `Logs` e `Diagnostics`. O `state.json` é gravado de forma atômica (arquivo temporário e substituição, com `state.json.bak`), com versão de esquema e SHA-256 do conteúdo. Esquema mais novo é recusado; arquivo corrompido usa o backup; se ambos falharem, um novo ciclo começa com carência (nunca uma reinicialização inesperada). Pontos de reanálise (reparse points) são recusados.

## Execução da reinicialização

1. O motor cria um pedido de reinicialização (identificador, motivo, iniciado pelo usuário ou automático, forçar aplicativos, instalar atualizações).
2. Em reinicialização automática, o serviço **relê a política** e confirma; se não for mais permitido, cancela.
3. Se o Windows já estiver desligando, nada é enviado.
4. `InitiateShutdownW` com período de espera 0 e `SHUTDOWN_RESTART`; `SHUTDOWN_FORCE_OTHERS` somente em ForceAppsAfterCountdown; `SHUTDOWN_INSTALL_UPDATES` quando `CoordinateRestartRequests` está ligada e há atualizações pendentes (se o Windows rejeitar o sinalizador, a chamada é repetida sem ele).
5. A reinicialização só é **confirmada** por um novo boot de kernel. Sem ele em 10 minutos, a tentativa conta como falha.

Veja [Modos de reinicialização](Modos-de-Reinicializacao).

## Decisões de projeto

| Decisão | Motivo |
|---|---|
| Serviço C# e agente WPF self-contained | Sem pré-requisito de runtime, sem PowerShell 7, sem Electron e sem módulos externos. |
| Toast WinRT com atalho e AppUserModelID, sem Windows App SDK | O App SDK exige bootstrapper e runtime para aplicativos não empacotados. |
| Agente iniciado por sessão pelo serviço | O serviço enxerga logon, desbloqueio e troca de console; o usuário não consegue iniciar uma segunda cópia. |
| `FullBootOnly` e `RestartOrFullShutdown` equivalentes | Uma nova sessão de kernel é um boot completo nos dois casos; manter os dois valores evita quebrar atribuições. |
| Causa de desligamento desconhecida é aceita | Uma nova sessão de kernel realmente iniciou; recusar puniria o usuário por eventos ausentes. |
| Prazo é o momento da reinicialização | Simples de explicar a usuários e auditores; a contagem o antecede. |
| Extensões de carência limitadas a 3 | Evita adiamento sem fim por suspensões ou logons repetidos. |
| Gerador em Python para o ADMX | Um catálogo gera ADMX, ADML, C#, documentação e rastreabilidade, sem duplicatas editadas à mão. |

## Veja também

* [Como funciona o ciclo](Como-Funciona-o-Ciclo)
* [Modelo de segurança](Modelo-de-Seguranca)
* [Registros de log](Registros-de-Log)
