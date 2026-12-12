# Detecção de boot e Fast Startup

English: [Boot Detection and Fast Startup](Boot-Detection-and-Fast-Startup)

O ciclo só reinicia quando o Windows inicia uma **nova sessão de kernel** que a política aceita. Esta página explica como o serviço reconhece cada tipo de boot, quais eventos do Windows usa e como o Fast Startup (Inicialização Rápida) é tratado. O Reboot Manager **nunca desativa o Fast Startup**.

## Por que o uptime do Windows engana

Com o Fast Startup, "Desligar" não encerra a sessão de kernel: o Windows grava uma sessão de kernel hibernada e a retoma no próximo boot. Por isso o uptime exibido pelo Windows (por exemplo, no Gerenciador de Tarefas) pode não zerar depois de um desligamento. Uma reinicialização, ao contrário, sempre cria uma nova sessão de kernel. O Reboot Manager mede o ciclo desde o último boot **válido**, e não desde o último desligamento.

## Como o serviço reconhece um novo boot

O serviço guarda no estado do ciclo o último contador de tempo e o horário em que viu o dispositivo. Uma nova sessão de kernel é detectada quando:

* o contador monotônico retrocede (ele recomeça do zero a cada boot de kernel), ou
* o dispositivo foi visto pela última vez **antes** do início do kernel atual.

A tolerância entre dois horários de boot que ainda contam como o mesmo boot é `BootTimeToleranceSeconds` (padrão 120, faixa 30 a 900). Ela absorve ajustes de sincronização de relógio. Uma mudança de relógio maior que a tolerância registra o evento 1012, mas não move prazos.

## Classificação do desligamento anterior

O serviço consulta o Log do Sistema para classificar o que antecedeu o boot atual:

| Evidência | Classificação | Conta como novo ciclo? |
|---|---|---|
| Evento 6008 do provedor `EventLog` perto do início do kernel | Desligamento inesperado (`ColdBootUnexpected`) | Sim |
| Evento 1074 do `User32` com palavra de reinicialização no tipo | Reinicialização (`ColdBootAfterRestart`) | Sim |
| Evento 1074 do `User32` com palavra de desligamento no tipo | Desligamento completo (`ColdBootAfterShutdown`) | Sim, se `AcceptFullShutdown = 1` (padrão) |
| Nenhuma evidência | Causa desconhecida (`ColdBootUnknownCause`) | Sim |
| Evento 27 do `Microsoft-Windows-Kernel-Boot`, tipo de boot `0x1`, na sessão de kernel atual | Boot híbrido do Fast Startup (`HybridBoot`) | Sim, se `AcceptHybridShutdown = 1` **ou** `BootValidationMode = RestartOrShutdown` |

Observações:

* O tipo do evento 1074 é um texto localizado. O serviço procura palavras em inglês, português, espanhol, alemão, francês, italiano e holandês. Uma causa que não pode ser determinada é **aceita** como boot completo, porque uma nova sessão de kernel realmente iniciou e recusá-la puniria o usuário por eventos ausentes.
* O evento 27 do Kernel-Boot **não é documentado oficialmente** pela Microsoft. Os significados `0x1` (Fast Startup) e `0x2` (retomada de hibernação) vêm de fontes da comunidade. Quando o evento está ausente ou ilegível, um boot com Fast Startup não é reconhecido como reinicialização, que é o resultado conservador: o ciclo continua.
* Suspensão, retomada de hibernação, logoff, bloqueio e troca de usuário nunca zeram o ciclo. O serviço registra a retomada (evento 1013) quando o dispositivo ficou suspenso, hibernado ou em Fast Startup por mais de 60 segundos.

## Políticas relacionadas

| Política | Valor | Padrão | Efeito |
|---|---|---|---|
| Configurar o Modo de Validação do Boot | `BootValidationMode` | `0` = FullBootOnly | `FullBootOnly (0)` e `RestartOrFullShutdown (1)` são equivalentes no Windows: ambos exigem nova sessão de kernel. `RestartOrShutdown (2)` também aceita o boot híbrido do Fast Startup. |
| Aceitar Desligamento Completo | `AcceptFullShutdown` | Habilitado (1) | Um desligamento completo seguido de boot a frio inicia um novo ciclo. Desabilitado: só a reinicialização inicia; o uptime continua acumulando após um desligamento (evento 1011). |
| Aceitar Desligamento Híbrido | `AcceptHybridShutdown` | Desabilitado (0) | Um boot híbrido inicia um novo ciclo. |
| Configurar o Cálculo do Uptime | `UptimeCalculation` | `0` = IncludeSleep | `IncludeSleep` usa `GetTickCount64`, o mesmo relógio do Gerenciador de Tarefas. `ExcludeSleep` usa `QueryUnbiasedInterruptTime` e conta só o tempo em execução; os prazos exibidos passam a ser estimativas. |
| Configurar a Tolerância do Horário de Boot | `BootTimeToleranceSeconds` | 120 | Veja acima. |

Os [Perfis de referência](Perfis-de-Referencia) não alteram nenhum desses valores: todos usam os padrões acima.

## Escolha recomendada

* Mantenha `AcceptHybridShutdown = 0` quando o objetivo é aplicar atualizações e reiniciar o kernel. Aceitar o Fast Startup permite cumprir a política com "Desligar", mas atualizações pendentes e reinício de drivers podem não ser aplicados.
* Mantenha `AcceptFullShutdown = 1` para que usuários que desligam o computador no fim do dia também reiniciem o ciclo.
* Se os dispositivos usam Fast Startup, considere informar os usuários (por exemplo, em `InitialMessage` ou `FooterMessage`) que a reinicialização é a ação que zera o ciclo. Veja [Variáveis de mensagem](Variaveis-de-Mensagem).

## Evidência inconclusiva

Se o serviço não consegue ler as informações de boot (`BootInconclusive`, evento 1900), **nenhuma reinicialização automática** é solicitada até que a leitura volte a funcionar. Notificações continuam.

## O que o Reboot Manager nunca faz

* Nunca desativa o Fast Startup nem altera a hibernação.
* Nunca trata suspensão, hibernação ou logoff como reinicialização.
* Nunca cancela reinicializações do Windows Update, do Intune ou do Configuration Manager; uma reinicialização por qualquer origem conta como boot válido.

## Veja também

* [Como funciona o ciclo](Como-Funciona-o-Ciclo)
* [IDs de evento](IDs-de-Evento) (1010 a 1014 e 1900)
* [Limitações conhecidas](Limitacoes-Conhecidas) (itens 4 e 5)
* [Solução de problemas](Solucao-de-Problemas)
