# Arquitetura

English: [ARCHITECTURE.md](Architecture)

## Componentes

```mermaid
flowchart LR
  subgraph Admin["Administração"]
    Intune["Intune: importação de ADMX, app Win32,<br>Remediations, Custom Compliance"]
    GPO["Group Policy<br>(Central Store)"]
  end
  Reg[("HKLM\SOFTWARE\Policies\<br>Jornada365\RebootManager")]
  subgraph S0["Sessão 0 (LocalSystem)"]
    Svc["RebootManager.Service.exe<br>política, máquina de estados, reinicialização"]
    State[("ProgramData\...\State\state.json")]
    Status[("HKLM\SOFTWARE\Jornada365\<br>RebootManager\Status")]
  end
  subgraph S1["Sessão de cada usuário"]
    UI["RebootManager.UI.exe --agent<br>notificação, janela, ícone na bandeja"]
  end
  Diag["RebootManager.Diagnostics.exe<br>status, simulate, preview"]
  Intune --> Reg
  GPO --> Reg
  Reg -->|RegNotifyChangeKeyValue| Svc
  Svc <--> State
  Svc --> Status
  Svc -->|CreateProcessAsUser| UI
  UI <-->|"pipe nomeado (ACL, 64 KB, comandos fechados)"| Svc
  Diag <-->|pipe nomeado| Svc
  Status --> Intune
```

| Projeto | Destino | Papel |
|---|---|---|
| `RebootManager.Core` | `net472` | Catálogo, leitura e validação de políticas; máquina de estados (`RebootEngine`); cálculo de adiamento, prazo, calendário de manutenção, exceções e estágios; evidências e rastreamento de boot; ordem das chamadas de reinicialização (`RestartPlan`); gravação atômica do estado; log CMTrace; validação de identidade visual; modelos de mensagem; idiomas; simulador. Sem API do Windows: totalmente testável. |
| `RebootManager.IPC` | `net472` | Contratos, enquadramento, validação, limite de taxa, servidor e cliente do pipe. |
| `RebootManager.Service` | `net472` | Serviço do Windows (LocalSystem): lê políticas, inspeciona eventos de boot, enumera sessões, inicia o agente por sessão, executa a reinicialização e publica o status. |
| `RebootManager.UI` | `net472` (WPF) | Agente do usuário. Nunca roda na sessão 0 e nunca elevado. |
| `RebootManager.Diagnostics` | `net472` | Ferramenta de linha de comando. Não consegue reiniciar o computador. |

Os programas usam o .NET Framework que faz parte do Windows (4.7.2 ou posterior), então nada é instalado além do próprio produto:
17 arquivos, cerca de 2 MB. Os mesmos arquivos rodam em x64 e, de forma nativa, no Windows 11 para ARM64. As medições e as
alternativas, inclusive Rust, estão no [ADR 0001](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0001-runtime.md); o motivo de o instalador ser um conjunto de scripts
PowerShell está no [ADR 0002](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0002-installer.md).

A interface nunca roda como SYSTEM e o serviço nunca mostra interface. Todas as decisões de reinicialização são do serviço; o
agente apenas exibe e encaminha as escolhas do usuário.

## Políticas

`tools/policy_catalog.py` é a fonte única (102 políticas, 115 valores de registro). `tools/generate.py` gera o ADMX, os dois ADMLs,
o catálogo C#, a referência de políticas nos dois idiomas, os perfis e a matriz de rastreabilidade. O CI falha quando os arquivos
gerados estão desatualizados ou quando um valor de registro não é usado pelo código.

Em execução:

1. `RegistryPolicySource` lê a visão de 64 bits da chave de políticas (variáveis de ambiente nunca são expandidas). O serviço é
   avisado das mudanças e também relê a chave em cada avaliação, então um aviso perdido nunca deixa uma política antiga valendo.
2. `PolicyLoader` normaliza tipos e faixas (números gravados como `REG_SZ` são aceitos) e registra valores desconhecidos como aviso.
3. `PolicyValidator` confere as regras de sentido (limite de aviso menor que o tempo máximo, sequência decrescente, dias, horários,
   cores, URLs, locais das imagens...).
4. Uma política **válida** vira a última política válida (guardada no estado). Com uma política **inválida** os lembretes continuam com
   a última válida, `PolicyValid` fica falso e **nenhuma reinicialização automática** acontece até a correção. Sem uma política válida
   anterior valem os padrões (auditoria).
5. Uma política alterada passa a valer assim que fica dez segundos sem mudar. O Intune e a Política de Grupo gravam valor por valor, e
   metade de uma política não pode causar nem impedir uma reinicialização. Até lá vale a anterior, e nenhuma reinicialização
   automática é pedida.

## Modo efetivo (três chaves)

| Condição | Modo |
|---|---|
| `Enabled = 0` | Desativado |
| `AuditMode = 1`, `ManagementMode = AuditOnly` ou `SnoozeStrategy = AuditOnly` | Somente auditoria (apenas log) |
| `ManagementMode = NotifyOnly` ou `MandatoryRestart = 0` | Somente notificação (nunca reinicia) |
| Caso contrário, `RestartBehavior = Graceful` | Uma tentativa aceita pelo Windows; os aplicativos podem impedir |
| Caso contrário, `RestartBehavior = Mandatory` (padrão) | Novas tentativas; os aplicativos podem impedir |
| Caso contrário, `RestartBehavior = ForceAppsAfterCountdown` | Fecha os aplicativos: risco de perder dados |

Reinicialização automática exige **três configurações explícitas**: `ManagementMode = Enforce`, `MandatoryRestart = 1` e
`AuditMode = 0`. Os padrões nunca reiniciam um dispositivo.

## Relógio do ciclo

O relógio de parede não mede o ciclo. O serviço usa dois relógios monotônicos: `GetTickCount64` (inclui suspensão e hibernação) e
`QueryUnbiasedInterruptTime` (exclui), conforme `UptimeCalculation`. Temporizadores são guardados em milissegundos do ciclo, então
mudar o relógio, o fuso ou o horário de verão nunca move um prazo.

## Validação de boot

Um novo kernel é reconhecido por uma identidade que desaparece com ele (uma chave volátil do registro). O contador monotônico e o
relógio decidem quando a identidade não existe. Como o kernel anterior parou é lido do log do Sistema, do registro mais novo para
trás, até o início do kernel anterior ao atual:

| Evidência, nesta ordem | Classificação |
|---|---|
| Kernel-Power 41 ou EventLog 6008, gravados pelo kernel atual | Desligamento inesperado: queda de energia ou falha (aceito) |
| Kernel-Power 109 do kernel anterior, ação de energia 5 | Reinicialização |
| Kernel-Power 109 do kernel anterior, ação de energia 4 ou 6 | Desligamento completo |
| User32 1074 do kernel anterior, só quando falta o 109 | Reinicialização ou desligamento completo, pelo texto localizado |
| Nenhuma dessas | Causa desconhecida (aceita: um kernel novo realmente iniciou) |
| Kernel-Boot 27 do kernel atual, tipo 1 | Boot com Inicialização Rápida (híbrido) |
| Kernel-Boot 27 do kernel atual, tipo 2 | Retomada de hibernação |

O evento Kernel-General 12 marca onde um kernel termina e o próximo começa. O que decide é a posição dos registros, não a hora,
porque o relógio pode ter sido corrigido entre um e outro. Sempre que o Windows grava números, são eles que contam; por isso o
idioma do Windows não importa.

`BootValidationMode = FullBootOnly` e `RestartOrFullShutdown` se comportam igual (um kernel novo é um boot completo). Um boot com
Inicialização Rápida é aceito com `BootValidationMode = RestartOrShutdown` **ou** `AcceptHybridShutdown = 1`. O desligamento completo
conta com `AcceptFullShutdown = 1` (padrão). Suspensão, retomada de hibernação, saída da conta e troca de usuário nunca zeram o
ciclo. A Inicialização Rápida nunca é desativada. Evidência inconclusiva nunca pede reinicialização automática.

## Máquina de estados

```mermaid
stateDiagram-v2
  [*] --> Monitoring
  Monitoring --> Warning: limite de aviso
  Warning --> Snoozed: o usuário adia
  Snoozed --> Warning: fim do adiamento
  Warning --> FinalWarning: prazo - contagem, ou adiamentos esgotados
  Warning --> DeferredByException: contagem devida, calendário ou exceção segura
  Warning --> RestartPending: contagem devida, ninguém conectado
  DeferredByException --> FinalWarning: permitido de novo, nova contagem
  FinalWarning --> DeferredByException: fim da contagem, calendário ou exceção segura
  FinalWarning --> RestartInitiated: fim da contagem
  RestartPending --> RestartInitiated: prazo, ninguém conectado
  RestartPending --> FinalWarning: fim do intervalo, nova contagem
  RestartInitiated --> RestartPending: sem confirmação em 10 min
  RestartInitiated --> Warning: sem confirmação em 3 min, pedido do usuário
  RestartInitiated --> Monitoring: novo kernel confirmado
  Monitoring --> AuditOnly: modo de auditoria
  Monitoring --> PolicyError: política inválida
  Monitoring --> Disabled: Enabled = 0
```

O código tem mais dois estados, `RestartCompleted` e `Recovery`. Eles só existem dentro de uma avaliação e nunca são publicados; os
eventos 1601 e 1700 os informam.

### Regras do prazo

* O **prazo final** é o momento da reinicialização automática e o único horário que o usuário vê. O prazo *absoluto* é o último boot
  válido + `MaximumUptimeHours` (tempo do ciclo). Com o último adiamento, o prazo passa a ser o fim dele + a contagem final, se isso
  for mais cedo.
* A **contagem final** (`FinalCountdownMinutes`) termina no prazo. Sem ninguém conectado não há contagem, e a reinicialização vem no
  prazo.
* Pisos valem nos dois casos e protegem quem acabou de conhecer o produto: a reinicialização vem pelo menos
  `max(MinimumNoticeHours, FinalCountdownMinutes)` depois do momento em que o primeiro lembrete era devido, também quando não havia
  ninguém conectado ou uma reunião o segurou (um fim de semana sem lembretes e uma reinicialização agendada pelo usuário não contam);
  depois da instalação ou da recuperação do estado vale `FirstInstallGraceHours`, também através de boots; depois de retomar ou entrar na conta,
  `PostResumeGraceMinutes` / `PostLogonGraceMinutes` adiam a reinicialização (no máximo três vezes por ciclo; uma retomada e o logon
  logo depois dela são uma só).
* Os lembretes de um ciclo recomeçam, com o aviso inteiro e todos os adiamentos, quando a política passa a reiniciar o dispositivo
  sozinha, quando o tempo ligado volta a ficar abaixo do limite do aviso e depois de uma atualização do produto que se segue a
  reinicializações que falharam.
* Adiamentos nunca passam do prazo; o último é encurtado quando necessário. Nenhum adiamento é infinito.
* Exceções (apresentação, tela cheia, reunião, RDP, bateria, aplicativo crítico, sessão bloqueada, Windows Installer ocupado, vários
  usuários) seguram a contagem dentro de um limite por ciclo (`MaximumExceptionMinutes`). Com `DeadlinePrecedence = DeadlineWins` o
  prazo absoluto não é adiado por exceções; com `WindowsAndExceptionsFirst`, ele espera.
* O calendário de manutenção (janela, horário ativo, fim de semana) pode levar a reinicialização automática para o próximo horário
  permitido.
* Uma contagem que ninguém pôde ver (o dispositivo dormia, ninguém estava conectado) é mostrada de novo por pelo menos cinco minutos.
  Depois de uma hora de interrupções assim, um minuto precisa bastar, para que a reinicialização venha no fim.
* Uma contagem em andamento termina quando a reinicialização não é mais devida, por exemplo porque a política agora dá mais tempo
  (evento 1502). Uma reinicialização agendada pelo usuário continua, a menos que a política agora ative a auditoria ou desative o
  produto (evento 1304).
* O usuário pode agendar a reinicialização para um horário até o prazo e cancelar o agendamento até ela começar. Até a contagem não há
  lembretes. O serviço cancela o agendamento quando o prazo passa a vir antes do horário escolhido.

## Execução da reinicialização

1. O motor cria um pedido (`RestartRequest`: identificação, motivo, do usuário ou automático, forçar, instalar atualizações).
2. O pedido vem de uma avaliação, e toda avaliação **lê a política antes**. Enquanto a política está mudando, um pedido automático
   espera; se ela não permitir mais a reinicialização, a contagem termina sem reiniciar (evento 1502).
3. Se o Windows já estiver desligando (`SM_SHUTTINGDOWN`), nada é enviado.
4. `RestartPlan` decide quem pede ao Windows e como. A primeira chamada aceita encerra o plano:

   | Situação | Chamada |
   |---|---|
   | Graceful ou Mandatory, com usuário conectado | `InitiateShutdownW` com o token desse usuário: os aplicativos podem se opor por causa de trabalho não salvo |
   | ForceAppsAfterCountdown, ou ninguém conectado | `InitiateShutdownW` como serviço; `SHUTDOWN_FORCE_OTHERS` e `SHUTDOWN_FORCE_SELF` só em ForceAppsAfterCountdown |
   | O Windows recusa as opções (erro 87) | A mesma chamada sem *instalar atualizações* e *reabrir aplicativos* |
   | O Windows ainda recusa, por exemplo porque há vários usuários conectados (erro 1191) | `InitiateSystemShutdownExW` como serviço |

   Opções: `SHUTDOWN_INSTALL_UPDATES` com `CoordinateRestartRequests` ligado e atualizações pendentes; `SHUTDOWN_RESTARTAPPS` com
   `ReopenAppsAfterRestart` ligado e usuário conectado. O erro 1115 significa que o Windows já está desligando: isso é respeitado. O
   erro 1190 significa que alguém agendou outro desligamento. O Windows responde isso ao serviço, não ao único usuário conectado. Uma
   nova contagem vem depois de `RestartRetryCooldownMinutes`, sem contar como tentativa. 24 horas depois da primeira recusa, e na hora
   quando um usuário pediu a reinicialização, a chamada é repetida com `SHUTDOWN_GRACE_OVERRIDE` e toma o lugar daquele desligamento.
   `InitiateSystemShutdownExW` não tem essa opção: com vários usuários e sem forçar aplicativos, essas recusas passam então a contar
   como tentativas. Cada chamada e a resposta ficam no log do serviço (IDs 1600 e 1602).
5. A reinicialização só é **confirmada** por um novo kernel. Sem ele em 10 minutos (3 minutos quando o usuário pediu), a tentativa
   conta como falha; novas tentativas seguem `RestartRetryLimit` e `RestartRetryCooldownMinutes`. Tentativas que falharam são
   esquecidas quando a política muda o modo efetivo e depois de uma atualização do produto.
6. **Proteção contra loop**: depois de seis reinicializações automáticas em 24 h a próxima é bloqueada, e depois de duas seguidas a
   menos de 60 minutos do boot, uma terceira que também seria tão cedo. As reinicializações automáticas esperam então 24 h.

`AbortSystemShutdown` nunca é chamado: reinicializações do Windows Update, do Intune e do Configuration Manager nunca são canceladas,
e o Windows Update nunca é desativado.

## Sessões e agente

* O serviço inicia o agente em cada sessão elegível com o token do usuário conectado (`WTSQueryUserToken`, `CreateProcessAsUser`):
  todas as sessões interativas, ou só a do console com `SharedDeviceBehavior = NotifyConsoleOnly`.
* O agente só roda enquanto há algo a mostrar: um estágio de lembrete ou uma reinicialização agendada, em um modo que fala com o
  usuário. Em auditoria e com `Enabled = 0` nenhum agente roda.
* Há um agente por sessão. Quando ele termina e ainda é necessário, o serviço o inicia de novo, no máximo a cada dois minutos.
* Quando nenhum agente responde em uma sessão durante a contagem final, por exemplo porque outro software o bloqueia, o próprio Windows
  avisa o usuário depois de um minuto a que horas o computador reinicia (`WTSSendMessage`, evento 2101). Quando o Windows não informa
  as sessões, a mensagem vai para o console.

## IPC

* Pipe `\\.\pipe\Jornada365.RebootManager.v1`, criado com `FirstPipeInstance` para que outro processo não ocupe o nome.
* ACL: controle total para SYSTEM; leitura e escrita **sem** `CreateNewInstance` para Administradores e Usuários Autenticados;
  acesso pela rede negado.
* Enquadramento: tamanho em 4 bytes (little-endian) + JSON UTF-8, no máximo 64 KB, tempo limite de E/S de 10 s.
* Conjunto fechado de comandos: `GetStatus`, `WaitForUpdate`, `Snooze`, `RestartNow`, `ScheduleRestart`, `CancelSchedule`,
  `ReportNotification`, `ReportSignals`, `Log`, `Reevaluate`. Nenhum aceita caminho, linha de comando ou script.
* A identidade vem do handle do pipe e da impersonação em nível de identificação, nunca da mensagem. Ações exigem um usuário
  interativo em uma sessão elegível; `Reevaluate` exige administrador ou SYSTEM.
* Limite de taxa por processo (`IpcMaxRequestsPerMinute`). O cliente recusa um servidor que não esteja na sessão 0.

## Nomes e locais

| Item | Local ou nome |
|---|---|
| Programas | `C:\Program Files\Jornada365\RebootManager`, scripts em `Scripts` |
| Dados | `C:\ProgramData\Jornada365\RebootManager`: `State`, `Cache`, `Assets`, `Logs`, `Diagnostics` |
| Serviço | `J365RebootManager`, nome de exibição *Jornada 365 Reboot Manager*, LocalSystem, início automático com atraso, reinício após falha |
| Chave de políticas | `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` |
| Chave do produto | `HKLM\SOFTWARE\Jornada365\RebootManager`, com `Status` e a chave volátil `KernelSession` |
| Entrada em Configurações > Aplicativos | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Jornada365.RebootManager` |
| Identidade das notificações | AppUserModelID `Jornada365.RebootManager`: um atalho no menu Iniciar e um registro de cada usuário |

## Persistência

`state.json` é gravado de forma atômica: arquivo temporário com gravação direta e `File.Replace`, que mantém `state.json.bak`. O
arquivo tem versão de esquema e SHA-256 do conteúdo. Um esquema mais novo é recusado; um arquivo corrompido usa a cópia; se as duas
falharem, um novo ciclo começa com a carência de primeira instalação (nenhuma reinicialização inesperada). Links são recusados, e a
pasta de dados só é usada quando pertence ao SYSTEM ou aos administradores. Arquivos da versão 1.0 são lidos como estão: o ciclo
sobrevive à atualização.

## Logs

* Formato CMTrace: `J365-RebootManager-Service.log`, `-UI.log` (mensagens do agente recebidas pelo pipe), `-Policy.log` e os logs dos
  scripts `-Install.log`, `-Repair.log`.
* Local: pasta de logs do IME (`C:\ProgramData\Microsoft\IntuneManagementExtension\Logs`), com alternativa em
  `C:\ProgramData\Jornada365\RebootManager\Logs` (política `LogLocation`).
* Rotação por tamanho para arquivos `.lo_` e retenção por idade (`MaxLogSizeMB`, `LogRetentionDays`). Linhas escritas enquanto outro
  programa segura o arquivo são guardadas e gravadas depois.
* Log de Eventos de Aplicativo, origem `Jornada365-RebootManager`, IDs de 1000 a 2200 (página *IDs de evento* da wiki).

## Tratamento de falhas

* Um erro inesperado em uma avaliação é registrado (evento 1002) e a avaliação é repetida depois de uma pausa crescente. Depois de
  cinco seguidos o processo termina, e as configurações de recuperação do serviço o iniciam de novo (após 1, 1 e 5 minutos).
* O Windows pode demorar para dizer se uma atualização aguarda reinicialização. A pergunta corre em segundo plano, uma avaliação espera
  no máximo cinco segundos pela resposta e, até ela chegar, vale a anterior.
* Um clique do usuário espera no máximo dez segundos pela sua vez. Depois disso a resposta é que o serviço está ocupado, e nada
  acontece mais tarde.
* Pausas e limites de tempo do serviço contam desde o início do Windows; um relógio corrigido não bloqueia nem repete nada.
* O agente é iniciado de novo quando termina. Quando o serviço não responde, o agente espera cada vez mais e nunca desiste.
* Uma janela ou notificação que deixou de ser verdade é retirada: quando a contagem começa, quando o lembrete foi respondido em
  outro lugar ou quando o agente inicia de novo.

## Decisões de projeto

| Decisão | Motivo |
|---|---|
| Serviço C# + agente WPF sobre o .NET Framework do Windows | Nenhum runtime para instalar ou atualizar, 2 MB em vez de 182 MB, um pacote para x64 e ARM64 ([ADR 0001](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0001-runtime.md)). |
| Instalador PowerShell que funciona como uma transação | Legível pelo administrador, volta à versão anterior, também depois de uma interrupção ([ADR 0002](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0002-installer.md)). |
| Reinicializações educadas são pedidas com o token do usuário | O Windows recusa o pedido educado de um serviço quando há usuário conectado (erro 1191). |
| `ToastNotificationManager` do WinRT + atalho com AUMID, em vez do Windows App SDK | O App SDK exige um runtime para aplicativos sem pacote. |
| Agente iniciado pelo serviço em cada sessão | O serviço vê entrada, desbloqueio e troca de console; o usuário não consegue abrir uma segunda cópia. |
| Causa de desligamento desconhecida é aceita | Um kernel novo realmente iniciou; recusar puniria o usuário por eventos ausentes. |
| Números dos eventos antes do texto | O evento 1074 é gravado no idioma do Windows; Kernel-Power 109 e Kernel-Boot 27 trazem números. |
| Prazo = momento da reinicialização | Simples de explicar para usuários e auditores; a contagem vem antes dele. |
| No máximo 3 extensões de carência | Evita o adiamento sem fim por suspensão ou entrada repetida. |
| Gerador Python para o ADMX | Um catálogo alimenta ADMX, ADML, C#, documentação e rastreabilidade; nada é duplicado à mão. |
