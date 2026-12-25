# Perfis de referência

English: [Reference Profiles](Reference-Profiles)

O repositório traz sete perfis de referência: conjuntos prontos de valores de política para começar a implantação ou para servir de base à sua configuração. Esta página compara os perfis, explica o que cada um define e como aplicá-los. **Os perfis são documentação, não arquivos de importação do Intune.** Eles não são aplicados automaticamente: você os aplica configurando as políticas ADMX (Intune ou Group Policy) com os mesmos valores.

## Comparação

Colunas em horas, minutos e quantidades; "Modo" mostra o que o perfil faz quando aplicado.

| Perfil | Modo | Aviso a partir de | Prazo | Sequência de adiamento | Adiamentos | Contagem final |
|---|---|---|---|---|---|---|
| Audit | Somente auditoria | 120 h (5 dias) | 168 h (7 dias) | padrão | padrão | padrão |
| Relaxed | Reinicialização automática | 240 h (10 dias) | 336 h (14 dias) | `1440,720,480,240,120,60` | 6 | 30 min |
| Balanced | Reinicialização automática | 120 h (5 dias) | 168 h (7 dias) | `480,240,120,60,30` | 5 | 15 min |
| Strict | Reinicialização automática | 96 h (4 dias) | 120 h (5 dias) | `240,120,60,30` | 4 | 15 min |
| Critical | Reinicialização automática | 48 h (2 dias) | 72 h (3 dias) | `120,60,30` | 3 | 10 min |
| NotificationOnly | Somente notificar | 120 h (5 dias) | 168 h (7 dias) | `480,240,120,60,30` | 5 | padrão, só para uma reinicialização que o usuário agenda |
| SharedDevices | Reinicialização automática em janela noturna | 120 h (5 dias) | 168 h (7 dias) | `240,120,60` | 3 | 15 min |

"Padrão" significa que o perfil não define o valor e vale o padrão do produto (veja [Referência de políticas](Referencia-de-Politicas)).

## Valores de cada perfil

Os perfis de imposição (Relaxed, Balanced, Strict, Critical e SharedDevices) definem as três chaves da reinicialização automática: `AuditMode = 0`, `ManagementMode = 2` e `MandatoryRestart = 1`. Veja [Modos de reinicialização](Modos-de-Reinicializacao).

### Audit

Somente monitoramento, para medir o impacto antes de impor.

| Valor | Dado |
|---|---|
| `Enabled` | 1 |
| `AuditMode` | 1 |
| `ManagementMode` | 0 (AuditOnly) |
| `MaximumUptimeHours` | 168 |
| `WarningThresholdHours` | 120 |

Calcula prazos e registra logs, eventos e status, sem exibir nada ao usuário e sem reiniciar. É equivalente ao comportamento sem política, com os limites registrados de forma explícita.

### Relaxed

14 dias, primeiro aviso após 10 dias, seis adiamentos.

| Valor | Dado |
|---|---|
| `AuditMode`, `ManagementMode`, `MandatoryRestart` | 0, 2, 1 |
| `MaximumUptimeHours` | 336 |
| `WarningThresholdHours` | 240 |
| `SnoozeSequence` | `1440,720,480,240,120,60` |
| `MaximumSnoozes` | 6 |
| `FinalCountdownMinutes` | 30 |

### Balanced

7 dias, primeiro aviso após 5 dias, cinco adiamentos. É o destino sugerido depois do piloto.

| Valor | Dado |
|---|---|
| `AuditMode`, `ManagementMode`, `MandatoryRestart` | 0, 2, 1 |
| `MaximumUptimeHours` | 168 |
| `WarningThresholdHours` | 120 |
| `SnoozeSequence` | `480,240,120,60,30` |
| `MaximumSnoozes` | 5 |
| `FinalCountdownMinutes` | 15 |

### Strict

5 dias, primeiro aviso após 4 dias, quatro adiamentos.

| Valor | Dado |
|---|---|
| `AuditMode`, `ManagementMode`, `MandatoryRestart` | 0, 2, 1 |
| `MaximumUptimeHours` | 120 |
| `WarningThresholdHours` | 96 |
| `SnoozeSequence` | `240,120,60,30` |
| `MaximumSnoozes` | 4 |
| `FinalCountdownMinutes` | 15 |

### Critical

3 dias, primeiro aviso após 2 dias, três adiamentos. Para ambientes com requisitos rígidos de atualização.

| Valor | Dado |
|---|---|
| `AuditMode`, `ManagementMode`, `MandatoryRestart` | 0, 2, 1 |
| `MaximumUptimeHours` | 72 |
| `WarningThresholdHours` | 48 |
| `SnoozeSequence` | `120,60,30` |
| `MaximumSnoozes` | 3 |
| `FinalCountdownMinutes` | 10 |
| `MinimumNoticeHours` | 2 |

### NotificationOnly

Somente lembretes, nunca reinicia automaticamente.

| Valor | Dado |
|---|---|
| `AuditMode` | 0 |
| `ManagementMode` | 1 (NotifyOnly) |
| `MandatoryRestart` | 0 |
| `MaximumUptimeHours` | 168 |
| `WarningThresholdHours` | 120 |
| `SnoozeSequence` | `480,240,120,60,30` |
| `MaximumSnoozes` | 5 |

É o passo recomendado entre a auditoria e a imposição: o usuário é avisado e convive com o produto, e nenhum dispositivo reinicia por causa dele.

### SharedDevices

Computadores compartilhados: um contador por dispositivo, todas as sessões notificadas e reinicialização em janela noturna.

| Valor | Dado |
|---|---|
| `AuditMode`, `ManagementMode`, `MandatoryRestart` | 0, 2, 1 |
| `MaximumUptimeHours` | 168 |
| `WarningThresholdHours` | 120 |
| `SnoozeSequence` | `240,120,60` |
| `MaximumSnoozes` | 3 |
| `FinalCountdownMinutes` | 15 |
| `SharedDeviceBehavior` | 2 (DeferWhileMultipleUsers) |
| `MaintenanceWindowEnabled` | 1 |
| `AllowedDays` | `Mon,Tue,Wed,Thu,Fri,Sat,Sun` |
| `MaintenanceStartTime` e `MaintenanceEndTime` | `22:00` e `05:00` |
| `NoUserBehavior` | 0 (reiniciar no prazo) |
| `DeadlinePrecedence` | 1 (janelas e exceções primeiro) |

Com `DeadlinePrecedence = 1`, a reinicialização automática espera a janela noturna mesmo depois do prazo. Veja [Janelas de manutenção](Janelas-de-Manutencao) e [Dispositivos compartilhados](Dispositivos-Compartilhados).

## Arquivos de cada perfil

Os arquivos existem em duas formas para cada perfil:

| Pasta | Formato | Uso |
|---|---|---|
| [`examples/Policies/`](https://github.com/sesantanajr/Intune-RebootManager/tree/main/examples/Policies) | JSON (`profile`, `description`, `descricao`, `registryKey`, `values`) | Documentação e entrada para o simulador e o validador. **Não é um arquivo de importação do Intune.** |
| [`examples/Registry/`](https://github.com/sesantanajr/Intune-RebootManager/tree/main/examples/Registry) | `.reg` (UTF-16) | Apenas para **laboratório**: grava os valores direto em `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`. Não use em produção. |

Os `.reg` ativam a reinicialização automática nos perfis de imposição. Importe-os somente em máquinas de teste.

## Aplicar e testar

1. Escolha o perfil e configure as políticas correspondentes no Intune ([Intune: importação de ADMX](Intune-Importacao-ADMX)) ou na Política de Grupo ([Implantação via Política de Grupo](Implantacao-via-Group-Policy)).
2. Valide o arquivo do perfil: `RebootManager.Diagnostics.exe validate-policy --file examples\Policies\Balanced.json`.
3. Simule o comportamento ao longo de dias, sem tocar em nenhum dispositivo: `RebootManager.Diagnostics.exe simulate --profile Strict --user AlwaysSnooze --days 10`.
4. Liste os perfis embutidos: `RebootManager.Diagnostics.exe profiles`.

Veja [CLI de diagnóstico](CLI-de-Diagnostico) e [Testes e simulação](Testes-e-Simulacao).

## Escolhendo um perfil

| Situação | Perfil |
|---|---|
| Primeira semana em qualquer ambiente | Audit (padrão sem política) |
| Piloto com usuários reais, sem reinicialização automática | NotificationOnly |
| Frota geral de escritório | Balanced |
| Usuários que precisam de mais folga entre a primeira notificação e o prazo | Relaxed |
| Segurança ou conformidade exigem reinicializações frequentes | Strict ou Critical |
| Computadores compartilhados por vários usuários | SharedDevices |

A sequência sugerida é auditoria, depois notificação para um grupo piloto e, por fim, Balanced. Veja [Estratégia de implantação](Estrategia-de-Implantacao).

## Personalização

Os perfis são pontos de partida: ajuste identidade visual, mensagens, exceções e janelas além do que cada perfil define, conforme [Identidade visual](Identidade-Visual), [Variáveis de mensagem](Variaveis-de-Mensagem) e [Exceções e adiamentos automáticos](Excecoes). Mudanças em `MaximumUptimeHours`, `WarningThresholdHours` e `SnoozeSequence` precisam respeitar as regras de validação (o aviso vem antes do prazo e a sequência progressiva é decrescente).

## Veja também

* [Referência de políticas](Referencia-de-Politicas)
* [Estratégias de adiamento](Estrategias-de-Adiamento)
