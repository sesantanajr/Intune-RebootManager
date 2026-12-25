# CLI de diagnóstico

English: [Diagnostics CLI](Diagnostics-CLI)

`RebootManager.Diagnostics.exe` é a ferramenta de linha de comando para ler o status, conferir uma política, simular um perfil e ver a janela de lembrete. **Ela não consegue reiniciar o computador.** Fica ao lado do serviço, em `C:\Program Files\Jornada365\RebootManager`.

```powershell
$cli = 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe'
& $cli status
& $cli validate-policy
```

## Comandos

| Comando | Finalidade |
|---|---|
| `status [--json]` | Status em tempo real pedido ao serviço; se ele não responde, o último status publicado |
| `validate-policy [--file <policy.json>]` | Confere a política do registro ou um arquivo JSON e diz se ela reinicia o computador automaticamente |
| `effective-policy` | Valores efetivos da política, depois dos padrões e da normalização, em JSON |
| `simulate [opções]` | Executa o motor real em um relógio virtual com um perfil de referência |
| `preview [opções]` | Mostra a janela de lembrete com dados de exemplo |
| `reevaluate` | Pede ao serviço que releia a política e avalie agora (administradores) |
| `profiles` | Lista os perfis de referência |
| `version` | Versão do produto |
| `help` | Texto de ajuda, também mostrado sem nenhum comando |

| Código de saída | Significado |
|---|---|
| 0 | Sucesso |
| 1 | Erro, política inválida, ou comando, opção ou valor digitado errado |
| 2 | O serviço não responde (`status`, `reevaluate`) |

Uma opção digitada errada é um erro e mostra os valores aceitos. Ela nunca é ignorada, para que um script não teste algo diferente do que pediu.

## status

```powershell
& $cli status
& $cli status --json
```

Pede o status ao serviço pelo pipe nomeado. A saída em texto tem uma linha para cada item: versão do serviço, última avaliação, política (válida ou INVALID), conformidade, estado, modo, reinicialização automática, estágio, ciclo, uptime do ciclo, último boot válido, prazo, fim da contagem, fim do adiamento, reinicialização agendada, adiamentos usados e restantes, reinicialização pendente do Windows Update e o motivo pelo qual uma reinicialização está em espera (*Deferral*). Os horários são locais.

A linha **Automatic restart** responde à pergunta mais frequente. Ela diz `yes, after 168 h without a restart, or earlier after the last snooze; signed-in users see a countdown of 15 min` ou `no`, seguido das configurações que impedem a reinicialização.

Com `--json`, os mesmos dados saem em JSON, sem as configurações da interface. Se o serviço não responde (parado, não instalado, conexão recusada), a ferramenta mostra os valores da chave de status do registro como último status publicado e termina com 2. A saída em JSON é então um objeto com `ServiceReachable = false`, `Error` e `LastPublished`. Veja [Status e relatórios](Status-e-Relatorios).

## validate-policy

```powershell
& $cli validate-policy
& $cli validate-policy --file .\examples\Policies\Balanced.json
```

Lê a política de `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`, ou de um arquivo JSON de até 256 KB como os de `examples/Policies`, e mostra:

* a origem, a quantidade de valores configurados, o modo efetivo e o hash da política;
* se a política reinicia o computador automaticamente e, se não, quais configurações impedem isso;
* cada problema com a sua gravidade. Avisos não invalidam a política; erros invalidam;
* o resultado: `Result: VALID` ou `Result: INVALID (no automatic restart while invalid; last-known-good is kept)`.

Tipos errados, valores fora da faixa e contradições invalidam a política, por exemplo um limite de aviso que não é menor que o uptime máximo. O `Test-Configuration.ps1` usa este comando ([Referência dos scripts](Referencia-dos-Scripts)). Veja também [Solução de problemas](Solucao-de-Problemas).

## effective-policy

```powershell
& $cli effective-policy
```

Mostra em JSON cada configuração depois dos padrões e da normalização. O código de saída é 1 quando a política é inválida. O `Get-Configuration.ps1 -Effective` usa este comando.

## simulate

```powershell
& $cli simulate --profile Balanced
& $cli simulate --profile Strict --user Ignore --days 14
& $cli simulate --profile SharedDevices --uptime-hours 100 --json
```

Executa o mesmo motor do serviço em um relógio virtual. **Nenhuma reinicialização acontece; a que aparece na saída é simulada.**

| Opção | Valores | Padrão |
|---|---|---|
| `--profile` | Audit, Relaxed, Balanced, Strict, Critical, NotificationOnly, SharedDevices | `Balanced` |
| `--user` | `AlwaysSnooze` (adia sempre), `Ignore` (nunca reage), `RestartAtFirstReminder` (reinicia no primeiro lembrete) | `AlwaysSnooze` |
| `--days` | 1 a 60 | 10 |
| `--uptime-hours` | 0 a 2000: uptime do dispositivo no início da simulação | 0 |
| `--json` | JSON com perfil, usuário, dias, modo e passos | Tabela |

O relógio virtual começa em 5 de janeiro de 2026, às 08:00 UTC, então os resultados podem ser reproduzidos. A tabela mostra a hora virtual, o uptime, o estado, o estágio e o evento. A simulação cobre só as decisões: não envolve o serviço, o agente, o registro nem o Windows e não substitui um piloto. Veja [Testes e simulação](Testes-e-Simulacao).

## preview

```powershell
& $cli preview --stage Critical --lang pt-BR --theme Dark
& $cli preview --stage FinalCountdown --screenshot "$env:TEMP\contagem.png"
```

Mostra a janela de lembrete com dados de exemplo e espera até que ela seja fechada. A janela não se conecta ao serviço e mostra a faixa "Pré-visualização: dados de exemplo, nenhuma reinicialização ocorrerá".

| Opção | Valores | Padrão |
|---|---|---|
| `--stage` | `Normal`, `Warning`, `Critical`, `FinalCountdown`, `Scheduled` | `Warning` |
| `--lang` | `en-US`, `pt-BR` | Idioma de exibição do usuário |
| `--theme` | `Light`, `Dark` | Tema do Windows |
| `--screenshot` | Arquivo PNG: a janela é desenhada no arquivo com o dobro do tamanho, sem aparecer na tela, e a ferramenta termina | Nenhum |

Todas as imagens da janela nesta wiki foram feitas com este comando (`tools/Save-Screenshots.ps1`: dois idiomas, dois temas, cinco situações). Elas estão em [Notificações](Notificacoes).

## reevaluate

```powershell
& $cli reevaluate
```

Pede ao serviço que releia a política e avalie imediatamente. O serviço aceita isso só de um administrador ou do LocalSystem. A ferramenta mostra `Re-evaluation requested.` (0), `Refused: <motivo>` (1) ou `Service not reachable` (2). O comando não inicia uma reinicialização; o motor continua seguindo a política. Uma política que acabou de mudar passa a valer dez segundos depois. O `Remediate-RebootCompliance.ps1` usa este comando ([Intune: Correções](Intune-Correcoes)).

## Usos comuns

| Objetivo | Comando |
|---|---|
| O produto está funcionando? | `status` |
| Minha política é válida e ela reinicia o computador? | `validate-policy` |
| Como ficaria o ciclo com o perfil X? | `simulate --profile X` |
| Como o usuário verá o aviso? | `preview --stage Warning --lang pt-BR` |
| Avaliar logo depois de mudar a política | `reevaluate` |

## Observações

* Todos os comandos, exceto `reevaluate`, só leem.
* A ferramenta fala com o serviço pelo pipe nomeado `\\.\pipe\Jornada365.RebootManager.v1`; o serviço confere quem está chamando ([Modelo de segurança](Modelo-de-Seguranca)).
* Em scripts, use `--json` e o código de saída em vez de ler a saída em texto.
