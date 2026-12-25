# Janelas de manutenção

English: [Maintenance Windows](Maintenance-Windows)

O calendário de manutenção restringe **quando** uma reinicialização automática pode começar. Ele combina três regras: janela de manutenção, horário ativo e pausa no fim de semana. Esta página explica cada uma, como interagem com o prazo e como configurá-las. O calendário não segura os lembretes, com exceção da pausa de fim de semana, e não altera o horário ativo do Windows Update.

## Regras

| Regra | Políticas | Efeito |
|---|---|---|
| Janela de manutenção | `MaintenanceWindowEnabled` (padrão 0), `AllowedDays`, `MaintenanceStartTime`, `MaintenanceEndTime` | A reinicialização automática (fim da contagem, ou dispositivo sem usuário) só ocorre dentro dos dias e horários permitidos. |
| Horário ativo | `ActiveHoursStart`, `ActiveHoursEnd` | A reinicialização automática não começa dentro do horário em que o usuário normalmente trabalha. |
| Fim de semana | `WeekendBehavior` (`0` Normal, `1` PauseReminders) | Com `PauseReminders`, sábado e domingo não exibem lembretes e a reinicialização automática espera. |

Os horários são **locais** e estão em 24 horas (`HH:mm`). O calendário usa o fuso do dispositivo; o prazo em si é medido em relógio monotônico e não muda com o fuso ou o horário de verão.

### Janela de manutenção

* `AllowedDays`: dias separados por vírgula, com `Mon,Tue,Wed,Thu,Fri,Sat,Sun`. Padrão: todos os dias.
* `MaintenanceStartTime` e `MaintenanceEndTime`: padrão `22:00` e `05:00`.
* A janela **pode atravessar a meia-noite** e pertence ao dia em que começa. Exemplo: `22:00` a `05:00` com `AllowedDays = Fri` permite sexta 22:00 até sábado 05:00.
* O início e o fim não podem ser iguais (a política fica inválida) e `AllowedDays` precisa usar os nomes acima.
* Uma janela menor que a contagem final mais 15 minutos gera aviso do validador.

### Horário ativo

* `ActiveHoursStart` (padrão 8) e `ActiveHoursEnd` (padrão 17), horas inteiras de 0 a 23.
* O horário ativo só é aplicado quando **pelo menos um** dos dois valores está configurado. Com nenhum configurado, a regra fica desligada, apesar dos padrões 8 e 17.
* Início e fim não podem ser iguais. Um horário ativo que atravessa a meia-noite é aceito (início maior que o fim).
* É o horário ativo da própria solução. O horário ativo do Windows Update não é alterado.

### Fim de semana

`WeekendBehavior = 1` (`PauseReminders`) não exibe lembretes no sábado e no domingo. Um prazo que vence no fim de semana é tratado na segunda-feira, salvo se o prazo prevalecer (veja abaixo). A contagem final já em andamento continua a ser exibida.

Quando o limite do aviso é atingido no fim de semana, o primeiro lembrete vem na segunda-feira às 00:00, e o aviso mínimo conta a partir daí. Assim, um dispositivo cujo usuário não recebeu nenhum lembrete antes do fim de semana não é reiniciado nesse fim de semana, nem quando o prazo prevalece.

## Como o calendário interage com o prazo

Quando a contagem deveria começar ou termina fora de um horário permitido (ou o prazo chega, sem ninguém conectado), a reinicialização **espera** o próximo horário permitido e o estado fica `DeferredByException`. O motivo, `MaintenanceWindow`, `ActiveHours` ou `Weekend`, aparece para o usuário, na linha *Deferral* do `status` e no log do serviço. O serviço procura o próximo horário permitido em passos de 5 minutos, até 8 dias à frente, e reavalia nesse momento.

O que prevalece é decidido por `DeadlinePrecedence`:

| Valor | Efeito |
|---|---|
| `0` DeadlineWins (padrão) | No prazo absoluto (`MaximumUptimeHours`), a contagem começa mesmo fora da janela e do horário ativo. A janela só orienta *antes* do prazo. |
| `1` WindowsAndExceptionsFirst | A contagem aguarda o horário permitido, ainda que o prazo já tenha passado. |

Para garantir que reinicializações automáticas **só** ocorram na janela, use `DeadlinePrecedence = 1`. É o que o perfil SharedDevices faz (janela de 22:00 a 05:00, todos os dias). Veja [Perfis de referência](Perfis-de-Referencia) e [Dispositivos compartilhados](Dispositivos-Compartilhados).

Sem usuário conectado e com `NoUserBehavior = 0` (reiniciar no prazo), a reinicialização respeita a janela de manutenção quando `DeadlinePrecedence = 1`; com `DeadlineWins` o prazo prevalece.

## Exemplos

Reiniciar somente à noite, em dias úteis:

| Valor | Dado |
|---|---|
| `MaintenanceWindowEnabled` | 1 |
| `AllowedDays` | `Mon,Tue,Wed,Thu,Fri` |
| `MaintenanceStartTime` | `22:00` |
| `MaintenanceEndTime` | `05:00` |
| `DeadlinePrecedence` | 1 |

Não iniciar reinicializações no horário comercial, mas deixar o prazo prevalecer:

| Valor | Dado |
|---|---|
| `ActiveHoursStart` | 8 |
| `ActiveHoursEnd` | 18 |
| `DeadlinePrecedence` | 0 |

## Cuidados

* Combinar janela estreita, `DeadlinePrecedence = 1` e dispositivos desligados à noite pode atrasar a reinicialização por dias. O ciclo continua a lembrar o usuário (o estágio é Critical).
* Valide as horas com `RebootManager.Diagnostics.exe validate-policy`; erros de formato tornam a política inválida e suspendem a reinicialização automática. Veja [CLI de diagnóstico](CLI-de-Diagnostico).
* Teste o resultado com o simulador antes de implantar. Veja [Testes e simulação](Testes-e-Simulacao).

## Veja também

* [Prazos e contagem final](Prazos-e-Contagem-Final)
* [Exceções e adiamentos automáticos](Excecoes)
* [Referência de políticas](Referencia-de-Politicas)
