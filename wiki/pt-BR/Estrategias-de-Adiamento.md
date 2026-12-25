# Estratégias de adiamento

English: [Snooze Strategies](Snooze-Strategies)

O adiamento permite que o usuário adie o lembrete dentro de limites definidos pelo administrador. Esta página descreve as cinco estratégias, as regras que protegem o prazo final e as políticas que ajustam o comportamento. **Nenhuma estratégia permite adiamentos infinitos**: o prazo absoluto sempre se aplica.

## Estratégias

A estratégia é escolhida em *Configurar a Estratégia de Adiamento* (`SnoozeStrategy`, padrão `0` = Progressive).

| Valor | Estratégia | Comportamento |
|---|---|---|
| 0 | `Progressive` | Usa a sequência na ordem; cada adiamento é menor que o anterior. A duração do n-ésimo adiamento é o n-ésimo valor da sequência (o último valor é reutilizado se `MaximumSnoozes` for maior que a lista). |
| 1 | `Fixed` | Usa sempre o **primeiro** valor da sequência, até `MaximumSnoozes`. |
| 2 | `DeadlineOnly` | Usa o primeiro valor, **sem limite de quantidade**, até o prazo absoluto. `MaximumSnoozes` é ignorado. |
| 3 | `NoSnooze` | Mostra só notificações e a contagem final; nenhum adiamento é oferecido. |
| 4 | `AuditOnly` | Força o modo de auditoria (nada é exibido, nada é reiniciado). |

`SnoozeEnabled = 0` (o padrão é 1) desliga todos os adiamentos, como `NoSnooze`: o usuário só pode reiniciar agora ou agendar (quando permitido).

## Padrão

| Valor | Padrão |
|---|---|
| `SnoozeSequence` | `480,240,120,60,30` (8 h, 4 h, 2 h, 1 h e 30 min) |
| `MaximumSnoozes` | 5 |
| `MinimumSnoozeMinutes` | 15 |
| `AllowUserSelectedSnooze` | Desabilitado (0) |
| `IgnoredNotificationBehavior` | `0` = RemindAgain |
| `IgnoredNotificationTimeoutMinutes` | 10 |
| `NotificationRepeatMinutes` | 30 |

A sequência é uma lista de 1 a 20 números inteiros, em minutos, entre 1 e 10080, separados por vírgula. Com `Progressive`, a lista precisa ser **estritamente decrescente**; caso contrário a política é inválida.

## Regras que protegem o prazo

1. **Nunca passa do prazo.** Um adiamento termina, no máximo, no início da contagem final (*prazo menos contagem*). O último adiamento é **encurtado** quando necessário.
2. **Duração mínima.** Se um adiamento encurtado ficaria menor que `MinimumSnoozeMinutes`, nenhum adiamento é oferecido; os lembretes continuam até a contagem final começar.
3. **Esgotamento.** Quando o número de adiamentos acaba e o último termina, a contagem final começa, mesmo antes do prazo absoluto. Por isso, nos modos de reinicialização automática, o prazo do lembrete muda com o último adiamento: passa a ser o fim dele mais a contagem final. A janela e a notificação avisam antes do clique: "Este é o último adiamento. Quando ele terminar, o computador será reiniciado após uma contagem regressiva." Os pisos continuam valendo ([Prazos e contagem final](Prazos-e-Contagem-Final#pisos-de-proteção)): o aviso mínimo ou o tempo após um logon podem levar a reinicialização para mais tarde, e os lembretes preenchem esse intervalo.
4. **Por dispositivo.** Os adiamentos são contados por dispositivo, não por usuário, e sobrevivem à reinicialização do serviço, à atualização e à reinstalação (o estado é preservado). Um novo boot válido abre um ciclo novo e zera a contagem.
5. **Sem adiamento na contagem final.** Durante a contagem final o pedido é recusado (`CountdownActive`).
6. **Dispositivo vencido.** Com `OverdueBehavior = 1` (FinalCountdownAfterGrace), um dispositivo que já está vencido no primeiro lembrete não recebe adiamentos: a reinicialização vem depois da carência pós-logon ou da contagem final, o que for maior, contada do primeiro lembrete; a contagem é a última parte desse tempo. Veja [Prazos e contagem final](Prazos-e-Contagem-Final).
7. **Um por vez.** Enquanto um adiamento está em curso, outro não é aceito (`AlreadySnoozed`).
8. **Reinicialização agendada.** Enquanto o usuário tem uma reinicialização agendada, não há o que adiar: nenhum adiamento é oferecido, e um que esteja em curso espera. Ele continua se o usuário cancelar o agendamento.

## Adiamento escolhido pelo usuário

Com `AllowUserSelectedSnooze = 1`, o botão de adiamento oferece uma lista de durações até a máxima disponível. As opções vêm de 15 min, 30 min, 1 h, 2 h, 4 h, 8 h e 24 h, limitadas ao máximo disponível naquele momento e à duração mínima. Cada escolha **consome um adiamento**, mesmo sendo menor.

## Notificação ignorada e janela fechada

| Situação | Comportamento |
|---|---|
| A janela fica aberta sem interação por `IgnoredNotificationTimeoutMinutes` | `RemindAgain`: mostra de novo após o intervalo de repetição, sem consumir adiamento. `ConsumeSnooze`: conta como um adiamento. |
| O usuário fecha a janela | Nunca concede nem consome adiamento; o lembrete volta após `NotificationRepeatMinutes`, ou no fim de um adiamento que outra pessoa pediu. |
| Contagem final | O tempo limite de notificação ignorada não se aplica. |

## Exemplos da sequência progressiva

Para a sequência padrão e `MaximumSnoozes = 5`:

| Adiamento | Duração |
|---|---|
| 1º | 8 h |
| 2º | 4 h |
| 3º | 2 h |
| 4º | 1 h |
| 5º | 30 min |

Quando o tempo restante até o início da contagem final é menor que a duração prevista, o adiamento é encurtado para caber. Se `MaximumSnoozes` for maior que a lista, o último valor (30 min) é reutilizado; se for menor, só os primeiros valores são usados. O validador emite avisos nesses casos.

## Estratégias por perfil

Os [Perfis de referência](Perfis-de-Referencia) usam sequências diferentes (por exemplo `240,120,60,30` no Strict e `120,60,30` no Critical). Use o simulador para ver o resultado sem tocar em um dispositivo:

```powershell
RebootManager.Diagnostics.exe simulate --profile Balanced --user AlwaysSnooze
```

Veja [CLI de diagnóstico](CLI-de-Diagnostico) e [Testes e simulação](Testes-e-Simulacao).

## Textos na interface

O botão de adiamento exibe "Lembrar mais tarde" quando não há duração definida e "Adiar {duração}" quando há (por exemplo, "Adiar 8 horas"). Os textos podem ser alterados com `SnoozeButtonText`; `{NextSnooze}` está disponível na mensagem. Veja [Variáveis de mensagem](Variaveis-de-Mensagem).

## Veja também

* [Referência de políticas](Referencia-de-Politicas)
* [Notificações](Notificacoes)
* [IDs de evento](IDs-de-Evento) (1300 a 1304)
