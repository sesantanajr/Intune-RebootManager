# CLI de diagnóstico

English: [Diagnostics CLI](Diagnostics-CLI)

`RebootManager.Diagnostics.exe` é a ferramenta de linha de comando do produto para consultar o status, validar a política, ver a política efetiva, simular ciclos, visualizar a janela de lembrete e pedir uma reavaliação. Esta página descreve cada comando, as opções e os códigos de saída. **A ferramenta nunca reinicia o computador.** Ela fica em `C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe`.

```powershell
$cli = "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe"
& $cli version
```

## Comandos

| Comando | Finalidade |
|---|---|
| `status [--json]` | Status do ciclo pedido ao serviço; se o serviço não responde, mostra o último status publicado no registro. |
| `validate-policy [--file <policy.json>]` | Valida a política do registro ou um arquivo JSON de exemplo. |
| `effective-policy` | Valores efetivos da política (JSON), depois dos padrões e da normalização. |
| `simulate --profile <nome> [...]` | Executa o motor real em um relógio virtual com um perfil de referência. |
| `preview --stage <estágio> [...]` | Mostra a janela de lembrete com dados de exemplo. |
| `reevaluate` | Pede ao serviço que releia a política e avalie agora (administradores). |
| `profiles` | Lista os perfis de referência. |
| `version` | Versão do produto. |

Sem argumentos, ou com um comando desconhecido, a ferramenta imprime a ajuda.

### Códigos de saída

| Código | Significado |
|---|---|
| 0 | Sucesso. |
| 1 | Erro ou política inválida. |
| 2 | Serviço inacessível no comando `status` (que ainda imprime o último status publicado). Nos demais comandos que falam com o serviço, como `reevaluate`, uma falha de comunicação termina com 1. |

## status

```powershell
& $cli status
& $cli status --json
```

Pede o status ao serviço pelo pipe nomeado (tempo limite de 10 segundos). A saída de texto mostra:

`State`, `Mode`, `Stage`, `Cycle`, uptime do ciclo (`d.hh:mm`), último boot válido, prazo, fim da contagem, adiamento até, reinicialização agendada, adiamentos usados e restantes, reinicialização pendente do Windows Update e o motivo de deferimento (`Deferral`, por exemplo `Exception:Presentation`, `MaintenanceWindow`).

Com `--json`, a saída é o status em JSON (sem os textos da interface). Se o serviço não responde, a ferramenta imprime os valores da chave `Status` do registro e termina com código **2**. Veja [Status e relatórios](Status-e-Relatorios) e [Referência do registro](Referencia-do-Registro).

## validate-policy

```powershell
& $cli validate-policy
& $cli validate-policy --file .\examples\Policies\Balanced.json
```

Mostra a origem (registro ou arquivo), a quantidade de valores configurados, o **modo efetivo**, o hash da política e a lista de problemas (erros e avisos), terminando com:

* `Result: VALID` (código 0);
* `Result: INVALID (no automatic restart while invalid; last-known-good is kept)` (código 1).

O arquivo pode ser um JSON de `examples/Policies` (objeto `values`) ou um objeto simples com nome e valor; o tamanho máximo é **256 KB**. É útil para validar um perfil **antes** de implantá-lo. O `Test-Configuration.ps1` é um invólucro deste comando. Veja [Referência dos scripts](Referencia-dos-Scripts).

## effective-policy

```powershell
& $cli effective-policy
```

Imprime em JSON todos os valores efetivos, depois de aplicar padrões e normalizar a política do registro. Termina com 1 se a política for inválida. Equivale a `Get-Configuration.ps1 -Effective`.

## simulate

Executa o **motor real** em um relógio virtual, sem tocar no sistema, com um dos perfis de [Perfis de referência](Perfis-de-Referencia).

```powershell
& $cli simulate --profile Balanced
& $cli simulate --profile Strict --user Ignore --days 14
& $cli simulate --profile SharedDevices --uptime-hours 100 --json
```

| Opção | Padrão | Descrição |
|---|---|---|
| `--profile <nome>` | `Balanced` | `Audit`, `Relaxed`, `Balanced`, `Strict`, `Critical`, `NotificationOnly` ou `SharedDevices`. Nome desconhecido: erro, código 1. |
| `--user <comportamento>` | `AlwaysSnooze` | `AlwaysSnooze` (adia sempre que pode), `Ignore` (ignora as notificações) ou `RestartAtFirstReminder` (reinicia no primeiro lembrete). |
| `--days <n>` | 10 | Duração simulada, de 1 a 60 dias. Valor fora da faixa ou inválido: usa 10. |
| `--uptime-hours <n>` | 0 | Uptime com que o dispositivo "começa", de 0 a 2000 horas (somam-se 5 minutos). Fora da faixa: usa 0. |
| `--json` | desligado | Saída em JSON com `profile`, `user`, `days`, `mode` e `steps`. |

O relógio virtual começa em 5 de janeiro de 2026, 08:00 UTC. A saída em texto tem uma linha por evento: hora virtual (UTC), uptime, estado, estágio e o que aconteceu (por exemplo, notificação mostrada, adiamento concedido, contagem iniciada, reinicialização solicitada). **É uma simulação do motor de decisão**: não envolve o serviço, o agente, o registro nem eventos do Windows, e não substitui um piloto real. Veja [Testes e simulação](Testes-e-Simulacao).

## preview

Abre a janela de lembrete do agente com **dados de exemplo**; nenhuma reinicialização ocorre.

```powershell
& $cli preview --stage Critical --lang pt-BR --theme Dark
& $cli preview --stage FinalCountdown --screenshot "$env:TEMP\contagem.png"
```

| Opção | Valores | Padrão |
|---|---|---|
| `--stage` | `Normal`, `Warning`, `Critical`, `FinalCountdown` | `Warning` |
| `--lang` | `en-US`, `pt-BR` | idioma de exibição do Windows: pt-BR se começar com `pt`, senão en-US |
| `--theme` | `Light`, `Dark` | tema padrão da política (`System`: segue o Windows) |
| `--screenshot <arquivo.png>` | grava a imagem da janela e encerra | desligado |

O comando inicia `RebootManager.UI.exe --preview` na mesma pasta e espera o término. Se o `RebootManager.UI.exe` não estiver ao lado, a ferramenta termina com erro. A janela mostra a faixa "Pré-visualização: dados de exemplo, nenhuma reinicialização ocorrerá". As imagens da wiki foram geradas assim. Veja [Notificações](Notificacoes) e [Identidade visual](Identidade-Visual).

## reevaluate

```powershell
& $cli reevaluate
```

Pede ao serviço que releia a política e avalie imediatamente, de modo que o usuário receba o lembrete atual. A saída é `Re-evaluation requested.` (código 0) ou `Refused: <motivo>` (código 1). Exige **administrador ou SYSTEM**: o serviço rejeita o pedido de outros usuários. O comando **não reinicia** o computador; a decisão de reiniciar continua sendo do serviço, conforme a política. É o que usa a correção [Remediate-RebootCompliance](Intune-Correcoes).

## profiles e version

```powershell
& $cli profiles
& $cli version
```

`profiles` lista os perfis embutidos que o simulador aceita; `version` imprime a versão do produto (três componentes, por exemplo `1.0.0`).

## Usos comuns

| Objetivo | Comando |
|---|---|
| O produto está funcionando? | `status` |
| Minha política é válida e qual será o modo efetivo? | `validate-policy` |
| Como ficaria o ciclo com o perfil X? | `simulate --profile X` |
| Como o usuário verá o aviso? | `preview --stage Warning --lang pt-BR` |
| Forçar uma nova avaliação depois de mudar a política | `reevaluate` |

Se um comando falha, veja [Solução de problemas](Solucao-de-Problemas) e [Exportando diagnósticos](Exportando-Diagnosticos).

## Veja também

* [Referência dos scripts](Referencia-dos-Scripts)
* [Registros de log](Registros-de-Log)
* [Modelo de segurança](Modelo-de-Seguranca)
