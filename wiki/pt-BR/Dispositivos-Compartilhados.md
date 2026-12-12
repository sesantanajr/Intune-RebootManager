# Dispositivos compartilhados e multiusuário

English: [Shared and Multi-User Devices](Shared-and-Multi-User-Devices)

Em computadores usados por mais de uma pessoa (quiosques, laboratórios, servidores de área de trabalho remota ou estações com troca rápida de usuário), o ciclo de reinicialização é **por dispositivo**, não por usuário. Esta página explica o que isso significa para avisos, adiamentos e reinicialização, as três opções de comportamento, o perfil `SharedDevices` e os cuidados de planejamento. Windows Server não foi testado (veja [Limitações conhecidas](Limitacoes-Conhecidas)).

## Como o produto trata várias sessões

* Há **um ciclo por dispositivo**: um prazo, um contador de adiamentos e um estado. Todos os usuários elegíveis veem o mesmo ciclo.
* O serviço inicia **um agente por sessão** de usuário elegível, com o token do próprio usuário, nunca elevado. Cada sessão mostra o lembrete com o mesmo conteúdo.
* Uma ação (adiar, agendar, reiniciar agora) feita em **qualquer** sessão elegível vale para o dispositivo inteiro. Adiar por um usuário adia para todos; **reiniciar agora reinicia o computador e encerra as sessões dos outros usuários**. A confirmação (`ConfirmRestartNow`, padrão habilitada) aparece antes.
* O nome do usuário que agiu fica registrado nos logs e eventos. Veja [Registros de log](Registros-de-Log).
* Sem nenhum usuário conectado, vale `NoUserBehavior` (veja abaixo).

## Comportamento em dispositivos compartilhados

A política *Configurar o Comportamento em Dispositivo Compartilhado* (`SharedDeviceBehavior`) tem três valores:

| Valor | Nome | Efeito |
|---|---|---|
| `0` (padrão) | `NotifyAllSessions` | Todas as sessões de usuário recebem o agente e o lembrete, e qualquer uma pode agir. |
| `1` | `NotifyConsoleOnly` | Somente a sessão do **console** (a sessão física) recebe o agente e pode agir. Sessões remotas e outras sessões não veem lembretes e **não podem** adiar nem reiniciar. |
| `2` | `DeferWhileMultipleUsers` | Todas as sessões são notificadas e, **enquanto mais de um usuário distinto estiver conectado**, a reinicialização automática é segurada (motivo `MultipleUsers`). A espera é limitada pelo orçamento de exceções (`MaximumExceptionMinutes`, padrão 120 minutos). |

Detalhes importantes:

* Com `DeferWhileMultipleUsers`, a segurança é uma **exceção** como as demais: depende de `MaximumExceptionMinutes` maior que zero e, com `DeadlinePrecedence = 0` (padrão), o prazo absoluto prevalece. Para que a espera valha também no prazo, use `DeadlinePrecedence = 1`. Veja [Exceções e adiamentos automáticos](Excecoes) e [Prazos e contagem final](Prazos-e-Contagem-Final).
* A contagem de "usuários distintos" compara nomes de usuário das sessões conectadas, sem diferenciar maiúsculas de minúsculas.
* `LockedSessionBehavior` (padrão `1` = `DeferWhileLocked`) segura a reinicialização quando **todas** as sessões conectadas estão bloqueadas. Com `0` (`ContinueCountdown`), a contagem continua mesmo bloqueada.
* `DeferDuringRdp` (padrão desabilitado) segura a reinicialização enquanto há uma sessão remota ativa.

## Sem usuário conectado

`NoUserBehavior` (padrão `0`) define o que acontece quando o prazo chega sem ninguém conectado:

| Valor | Nome | Efeito |
|---|---|---|
| `0` | `RestartAtDeadline` | Reinicia no prazo, sem contagem (ninguém para avisar), respeitando a janela de manutenção quando `DeadlinePrecedence = 1`. |
| `1` | `WaitForUser` | Espera o próximo logon; então aplica a carência pós-logon e a contagem. |

Em dispositivos compartilhados que ficam sem usuário à noite, `RestartAtDeadline` combinado com uma janela noturna reduz o impacto. Veja [Janelas de manutenção](Janelas-de-Manutencao).

## Perfil de referência

O perfil `SharedDevices` combina esses recursos: prazo de 168 h, aviso a partir de 120 h, três adiamentos (`240,120,60`), contagem final de 15 minutos, `SharedDeviceBehavior = 2`, janela de manutenção de `22:00` a `05:00` todos os dias, `NoUserBehavior = 0` e `DeadlinePrecedence = 1`. Veja a tabela completa em [Perfis de referência](Perfis-de-Referencia) e simule antes de implantar:

```powershell
RebootManager.Diagnostics.exe simulate --profile SharedDevices --days 14
```

O simulador usa um único usuário virtual; ele **não** reproduz a espera por vários usuários simultâneos.

## Recomendações

1. Use um grupo de **dispositivos** próprio para os compartilhados, com política separada (`SharedDevices` ou derivada).
2. Defina uma janela de manutenção fora do horário de uso e `DeadlinePrecedence = 1` se a reinicialização nunca deve ocorrer fora dela. Atenção: se o computador ficar desligado durante a janela, a reinicialização espera a próxima.
3. Reduza o número de adiamentos: como são por dispositivo, qualquer usuário pode consumi-los para os outros.
4. Considere `NotifyConsoleOnly` em servidores de área de trabalho remota, para que só o console aja; teste com seus usuários remotos, pois eles deixam de ver lembretes.
5. Explique aos usuários que *Reiniciar agora* afeta todos os usuários conectados.
6. Faça um piloto em um laboratório antes de generalizar. O repositório não traz testes automatizados com várias sessões simultâneas.

## Limitações

* Um ciclo por dispositivo: não há prazo individual por usuário.
* O produto não distingue "usuário primário" de outros.
* Windows Server e edições LTSC antigas não foram testados.

Veja [Limitações conhecidas](Limitacoes-Conhecidas) (item 11).

## Veja também

* [Exceções e adiamentos automáticos](Excecoes)
* [Estratégia de implantação](Estrategia-de-Implantacao)
* [Referência de políticas](Referencia-de-Politicas)
