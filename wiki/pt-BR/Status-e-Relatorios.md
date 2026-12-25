# Status e relatórios

English: [Status and Reporting](Status-and-Reporting)

O serviço publica localmente, a cada avaliação, um resumo do ciclo do dispositivo: estado, estágio, conformidade, prazo, adiamentos e validade da política. Esta página explica o que é publicado, como consultar (registro, CLI e scripts), como interpretar a conformidade e como usar o status em Remediations e em Conformidade personalizada. **O status é local**: o produto não envia dados para a internet nem para um serviço de relatórios.

## Onde está o status

| Forma | Como | Quando usar |
|---|---|---|
| Chave de registro `Status` | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | Fonte para scripts, Remediations e Conformidade personalizada. Disponível mesmo com o serviço parado (último retrato). |
| CLI | `RebootManager.Diagnostics.exe status [--json]` | Estado em tempo real pedido ao serviço, com contagem, adiamento, reinicialização agendada e motivo da espera (*Deferral*). |
| Script | `Get-Status.ps1 [-AsJson]` | Resumo com instalação, serviço e ciclo. Pergunta primeiro ao serviço; o campo `Source` diz se a resposta é atual ou o último status publicado. |

```powershell
& "$env:ProgramFiles\Jornada365\RebootManager\Scripts\Get-Status.ps1"
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" status --json
```

A lista completa de valores, com tipos e formatos, está em [Referência do registro](Referencia-do-Registro). Veja também [CLI de diagnóstico](CLI-de-Diagnostico) e [Referência dos scripts](Referencia-dos-Scripts).

## Habilitar e desabilitar

A política *Habilitar o Relatório Local de Conformidade* (`ComplianceReporting`, padrão habilitada) controla a publicação:

* Habilitada: a subchave `Status` é atualizada a cada avaliação do serviço (intervalo máximo padrão de 15 minutos, `EvaluationIntervalMinutes`; o serviço também pode avaliar antes disso).
* Desabilitada: o serviço **apaga** a subchave `Status`. Os scripts do Intune continuam funcionando, porque perguntam ao próprio serviço e só usam essa chave quando ele não responde: veja [Intune: Correções](Intune-Correcoes).

## Valores publicados

| Valor | Para que serve |
|---|---|
| `State`, `Mode`, `Stage` | Estado do ciclo, modo efetivo e estágio atual da notificação. |
| `Compliance` | `Compliant`, `WarningPeriod` ou `Overdue` (veja abaixo). |
| `UptimeHours` | Horas do ciclo atual (desde o último boot válido), com duas casas decimais. |
| `LastValidBootUtc`, `LastValidBootKind` | Início do ciclo e como o boot foi classificado. |
| `DeadlineUtc` | O prazo final (UTC), como os lembretes mostram ([definição](Prazos-e-Contagem-Final#definições)). Está sempre preenchido; o computador só reinicia nesse momento nos modos com reinicialização automática (`Mode`). |
| `SnoozesUsed`, `SnoozesRemaining` | Adiamentos usados e restantes (`unlimited` quando não há limite). |
| `PendingUpdateRestart` | 1 se há reinicialização pendente do Windows Update. |
| `PolicyValid`, `PolicyHash` | Validade da política e um hash dos valores efetivos. |
| `CycleId` | Identificador do ciclo atual. |
| `LastEvaluationUtc` | Quando o serviço avaliou pela última vez. |
| `Version` | Versão do serviço. |

## Conformidade

`Compliance` compara o tempo do ciclo com dois limites da política:

| Valor | Condição |
|---|---|
| `Compliant` | Uptime do ciclo abaixo de `WarningThresholdHours` (padrão 120 h). |
| `WarningPeriod` | Entre `WarningThresholdHours` e `MaximumUptimeHours` (padrão 168 h). |
| `Overdue` | Igual ou acima de `MaximumUptimeHours`. |

O cálculo vale em **todos os modos**, inclusive em auditoria: é a forma de medir o impacto antes de impor. `Compliance = Overdue` indica que o ciclo passou do limite máximo; não significa que o dispositivo foi ou será reiniciado. Isso depende do modo, e o aviso mínimo, as 24 horas depois da primeira instalação, uma carência, o calendário ou uma exceção ainda podem segurar a reinicialização: a linha *Deferral* do `status` diz o motivo. O uptime do ciclo não é o uptime do Windows (veja [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)).

## Usar o status no Intune

| Recurso | Uso |
|---|---|
| Remediations (`Detect-RebootCompliance.ps1`) | Imprime uma linha com `Compliance`, uptime, estágio, modo, prazo, adiamentos e reinicialização pendente; falha quando `Overdue`. O relatório do Intune mostra essa saída por dispositivo. Quando o serviço não responde, a linha traz uma estimativa e diz isso. |
| Remediations (`Detect-RebootManagerHealth.ps1`) | Relata programa ou serviço ausente, serviço desativado, parado ou que não responde, política inválida e falta de avaliação por mais de 5 horas (o maior intervalo que a política permite é de 4). |
| Conformidade personalizada | `Discovery-RebootCompliance.ps1` e `RebootCompliance.json` marcam como não conforme um dispositivo sem o produto, sem serviço em execução ou vencido. |

Veja [Intune: Correções](Intune-Correcoes) e [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada). O repositório não traz um painel de relatórios próprio: use os relatórios dessas funções do Intune ou colete os dados com seu próprio mecanismo.

## Interpretar combinações comuns

| Observação | Provável significado |
|---|---|
| `Mode = AuditOnly`, `Stage = None`, `Compliance = Overdue` | O dispositivo passou do limite, mas a instalação só audita (padrão). Nada é exibido nem reiniciado. |
| `PolicyValid = 0` | Política inválida; veja o log `Policy` e `validate-policy`. Os lembretes continuam com a última política válida, sem reinicialização automática. |
| `State = DeferredByException` | Uma exceção ou a janela de manutenção está segurando a contagem; veja `Deferral` na CLI (`Exception:...`, `MaintenanceWindow`, `ActiveHours`, `Weekend`). |
| `State = RestartPending` com `Compliance = Overdue` | As tentativas automáticas esgotaram ou aguardam intervalo; os lembretes continuam. Veja [Modos de reinicialização](Modos-de-Reinicializacao). |
| `LastEvaluationUtc` antiga e serviço em execução | O serviço pode estar travado: a verificação de saúde acusa após 5 horas e a correção o reinicia. |
| `LastValidBootUtc` antigo apesar de reinicializações ou desligamentos recentes | Os boots podem não ter sido aceitos pela política (evento 1011), então o ciclo continua acumulando. Veja `LastValidBootKind` e [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup). |

## Privacidade

O status contém estado do dispositivo e do ciclo, sem conteúdo de usuário, e é gravado em `HKLM`, sem permissões especiais (herda as padrão de `HKLM\SOFTWARE`). Veja [Privacidade](Privacidade).

## Veja também

* [Referência do registro](Referencia-do-Registro)
* [Exportando diagnósticos](Exportando-Diagnosticos)
* [Solução de problemas](Solucao-de-Problemas)
