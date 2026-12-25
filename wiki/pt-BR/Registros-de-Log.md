# Registros de log

English: [Logs](Logs)

O produto anota o que decide e por quê: em arquivos de log que o CMTrace e o OneTrace leem e, para os eventos importantes, no log Aplicativo do Windows.

## Arquivos

| Arquivo | Conteúdo |
|---|---|
| `J365-RebootManager-Service.log` | Ciclo, partidas do Windows, lembretes, adiamentos, exceções, contagem, reinicializações, erros. **Comece por aqui** |
| `J365-RebootManager-Policy.log` | A política carregada, cada mudança e cada valor inválido |
| `J365-RebootManager-UI.log` | O que o programa de lembretes de cada sessão informa, como `[session N] …` |
| `J365-RebootManager-Install.log` | Instalação, atualização e remoção |
| `J365-RebootManager-Repair.log` | `Repair.ps1` e `Reset-State.ps1` |

Eles ficam em `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs` quando essa pasta existe, para que o *Coletar diagnóstico* do Intune os inclua. Sem ela, ou com `LogLocation = 1`, os três logs do serviço ficam em `C:\ProgramData\Jornada365\RebootManager\Logs`, que só administradores podem ler. Os scripts não seguem o `LogLocation`; usam a pasta do Intune sempre que ela existe.

## Leitura

```powershell
Get-Content 'C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\J365-RebootManager-Service.log' -Tail 20
```

```text
<![LOG[[1500] Deadline reached at 167.8 h of uptime (mode MandatoryRestart).]LOG]!><time="09:41:07.512+180" date="12-12-2026" component="RebootManager.Service" context="" type="2" thread="12" file="">
```

* O número entre colchetes é o evento; a página [IDs de evento](IDs-de-Evento) explica todos.
* `type`: 1 informação, 2 aviso (amarelo no CMTrace), 3 erro (vermelho).
* `time` é a hora local com a diferença para o UTC em minutos.

| Pergunta | Procure |
|---|---|
| Uma partida do Windows foi aceita como reinicialização? | 1010 sim, 1011 não |
| Quem adiou, por quanto tempo? | 1300 quem, 1301 por quanto tempo, 1302 recusado |
| Por que a reinicialização está esperando? | 1400, 1401 para exceções; *The automatic restart waits* para o calendário e todo o resto. A linha *Deferral* do `status` traz o motivo que vale agora |
| Uma atualização aguarda reinicialização, e como isso foi reconhecido? | *Signs of an update that waits for a restart* |
| A reinicialização foi pedida, e o que o Windows respondeu? | 1600, 1602; a linha com *Calls:* traz cada chamada e a sua resposta |
| Alguém viu o lembrete? | 1201 a 1204 |

Mais: [Solução de problemas](Solucao-de-Problemas).

## Configurações

| Valor | Padrão | Significado |
|---|---|---|
| `LogLevel` | 2 | 0 erros, 1 também avisos, 2 também informações, 3 tudo |
| `DiagnosticMode` | 0 | 1 grava tudo e salva a última decisão em `Diagnostics\last-decision.json`. Desligue depois |
| `LogLocation` | 0 | 0 pasta do Intune quando existe, 1 sempre a pasta do produto |
| `MaxLogSizeMB` | 5 | 1 a 100. Um arquivo maior é renomeado para `<nome>-<data e hora>.lo_` e um novo começa |
| `LogRetentionDays` | 30 | 1 a 365. Arquivos `.lo_` mais antigos são apagados |
| `EventLogEnabled` | 1 | 0 não grava nada no log Aplicativo |

Os logs dos scripts começam um arquivo novo aos 2 MB e mantêm três antigos.

Um log nunca para o serviço: enquanto outro programa bloqueia um arquivo, as linhas esperam na memória (até 1.000) e são gravadas depois. Uma mensagem não consegue forjar uma entrada, porque os caracteres de controle e as marcas do formato são removidos.

## Log Aplicativo do Windows

Origem `Jornada365-RebootManager`. Ele recebe os eventos do ciclo e do serviço, não cada linha dos arquivos; a página [IDs de evento](IDs-de-Evento) diz quais estão só nos arquivos. O `LogLevel` não tem influência nele.

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Jornada365-RebootManager' } -MaxEvents 50 |
    Select-Object TimeCreated, Id, LevelDisplayName, Message
```

## Nomes nos logs

Os logs contêm os nomes do computador e das pessoas que receberam ou responderam a um lembrete, mas nada sobre os documentos, janelas ou reuniões delas ([Privacidade](Privacidade)). O `Export-Diagnostics.ps1` faz uma cópia sem os nomes ([Exportando diagnósticos](Exportando-Diagnosticos)).
