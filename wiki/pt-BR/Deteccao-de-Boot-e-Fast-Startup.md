# Detecção de boot e Fast Startup

English: [Boot Detection and Fast Startup](Boot-Detection-and-Fast-Startup)

O ciclo só reinicia quando o Windows inicia uma **nova sessão de kernel** que a política aceita. Esta página explica como o serviço reconhece cada tipo de boot, quais eventos do Windows usa e como o Fast Startup (Inicialização Rápida) é tratado. O Reboot Manager **nunca desativa o Fast Startup**.

## Por que o uptime do Windows engana

Com o Fast Startup, "Desligar" não encerra a sessão de kernel: o Windows grava uma sessão de kernel hibernada e a retoma no próximo boot. Por isso o uptime exibido pelo Windows (por exemplo, no Gerenciador de Tarefas) pode não zerar depois de um desligamento. Uma reinicialização, ao contrário, sempre cria uma nova sessão de kernel. O Reboot Manager mede o ciclo desde o último boot **válido**, e não desde o último desligamento.

## Como o serviço reconhece um novo boot

O serviço dá uma identidade a cada sessão de kernel e a guarda em uma chave do registro que desaparece com o kernel (`KernelSession`, uma chave volátil). Se a chave sumiu, há um kernel novo; correções de relógio não confundem essa verificação. Só quando ainda não há identidade guardada, por exemplo depois de atualizar da versão 1.0, o contador monotônico e o relógio decidem.

`BootTimeToleranceSeconds` (padrão 120, faixa 30 a 900) absorve pequenas correções de relógio na comparação de horários de boot. Uma mudança maior que a tolerância registra o evento 1012, mas não move prazos.

## Classificação do desligamento anterior

O serviço lê o Log do Sistema do registro mais novo para trás, até o início do kernel anterior ao atual:

| Evidência, nesta ordem | Classificação | Conta como novo ciclo? |
|---|---|---|
| `Kernel-Power` 41 ou `EventLog` 6008, gravados pelo kernel atual | Desligamento inesperado: queda de energia ou falha (`ColdBootUnexpected`) | Sim |
| `Kernel-Power` 109 do kernel anterior, ação de energia 5 | Reinicialização (`ColdBootAfterRestart`) | Sim |
| `Kernel-Power` 109 do kernel anterior, ação de energia 4 ou 6 | Desligamento completo (`ColdBootAfterShutdown`) | Sim, se `AcceptFullShutdown = 1` (padrão) |
| `User32` 1074 do kernel anterior, só quando falta o evento 109 | Reinicialização ou desligamento completo, pelo texto localizado | Como acima |
| Nenhuma dessas | Causa desconhecida (`ColdBootUnknownCause`) | Sim |
| `Kernel-Boot` 27 do kernel atual, tipo de boot `0x1` | Boot híbrido do Fast Startup (`HybridBoot`) | Sim, se `AcceptHybridShutdown = 1` **ou** `BootValidationMode = RestartOrShutdown` |

Observações:

* O `Kernel-General` 12 marca onde um kernel termina e o próximo começa. O que decide é a posição dos registros, não a hora, porque o relógio pode ter sido corrigido entre um e outro.
* Sempre que o Windows grava números, são eles que contam; por isso o idioma do Windows não importa. O texto do evento 1074 é localizado e só é usado quando falta o `Kernel-Power` 109, com palavras em inglês, português, espanhol, alemão, francês, italiano e holandês.
* Uma causa que não pode ser determinada é **aceita** como boot completo, porque uma nova sessão de kernel realmente iniciou e recusá-la puniria o usuário por eventos ausentes.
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

## Conferindo as evidências

```powershell
# Os registros que o serviço usa, do mais novo para o mais antigo (somente leitura)
Get-WinEvent -LogName System -MaxEvents 30 -FilterXPath "*[System[(EventID=12 or EventID=27 or EventID=41 or EventID=109 or EventID=1074 or EventID=6008)]]" |
    Select-Object TimeCreated, Id, ProviderName, Message
```

O `Export-Diagnostics.ps1` reúne os eventos de boot dos últimos 30 dias em `events-boot.txt`. O tipo do último boot válido é publicado em `LastValidBootKind` ([Status e relatórios](Status-e-Relatorios)).

## O que o Reboot Manager nunca faz

* Nunca desativa o Fast Startup nem altera a hibernação.
* Nunca trata suspensão, hibernação ou logoff como reinicialização.
* Nunca cancela reinicializações do Windows Update, do Intune ou do Configuration Manager; uma reinicialização por qualquer origem conta como boot válido.

## Veja também

* [Como funciona o ciclo](Como-Funciona-o-Ciclo)
* [IDs de evento](IDs-de-Evento) (1010 a 1014 e 1900)
* [Limitações conhecidas](Limitacoes-Conhecidas) (itens 4 e 5)
* [Solução de problemas](Solucao-de-Problemas)
