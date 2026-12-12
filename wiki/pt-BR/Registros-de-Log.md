# Registros de log

English: [Logs](Logs)

O Reboot Manager registra o que decide e por quê em arquivos de log no formato **CMTrace** e, para os eventos principais, no **Log de Eventos do Windows**. Esta página descreve os arquivos, o formato, os níveis, a rotação, a retenção e as políticas que os controlam. Os logs nunca contêm o conteúdo de documentos, reuniões ou janelas; para o que é coletado e anonimizado em um pacote de suporte, veja [Exportando diagnósticos](Exportando-Diagnosticos) e [Privacidade](Privacidade).

## Arquivos

| Arquivo | Quem escreve | Conteúdo |
|---|---|---|
| `J365-RebootManager-Service.log` | Serviço | Ciclo de vida, decisões do motor, notificações, adiamentos, contagem, reinicialização, falhas. Componente `RebootManager.Service`. |
| `J365-RebootManager-UI.log` | Serviço, a pedido do agente | Mensagens do agente de cada sessão, no formato `[session N] mensagem`. Componente `RebootManager.UI`. |
| `J365-RebootManager-Policy.log` | Serviço | Política carregada, alterada e cada problema de validação. Componente `RebootManager.Policy`. |
| `J365-RebootManager-Install.log` | `Install.ps1` e `Uninstall.ps1` | Instalação e desinstalação. |
| `J365-RebootManager-Repair.log` | `Repair.ps1` e `Reset-State.ps1` | Reparo e redefinição do estado. |
| `J365-RebootManager-Diagnostics.log` | `Export-Diagnostics.ps1` | Coleta de diagnósticos. |

## Onde ficam

`LogLocation` (política *Configurar o Local dos Logs*) escolhe a pasta dos três logs do serviço:

| Valor | Pasta |
|---|---|
| `0` IntuneLogsWithFallback (padrão) | `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs`, se existir; caso contrário, a pasta do produto |
| `1` ProductFolder | `C:\ProgramData\Jornada365\RebootManager\Logs` |

Se a pasta escolhida não puder ser usada (erro de E/S ou de permissão), o serviço volta para a pasta do produto. Os scripts de instalação e as ferramentas de suporte usam a pasta do Intune quando ela existe e, caso contrário, a pasta do produto. O produto **não altera** as permissões da pasta do Intune; ela só é usada quando já existe. Os arquivos ficam, assim, junto dos outros logs do Intune Management Extension.

## Formato

Cada linha é uma entrada CMTrace (`<![LOG[mensagem]LOG]!><time=... date=... component=... type=... thread=... file="">`), que o `CMTrace.exe` e o `OneTrace` leem com cores. O texto da mensagem começa com o identificador do evento entre colchetes quando há um (por exemplo, `[1500] ...`); veja [IDs de evento](IDs-de-Evento).

| Campo | Conteúdo |
|---|---|
| `type` | `1` informação, `2` aviso, `3` erro |
| `time` e `date` | Hora local, com o deslocamento do fuso, e data `MM-dd-aaaa` |
| `component` | Componente que gerou a entrada (veja a tabela acima) |

Exemplo ilustrativo de uma linha (os valores são inventados para mostrar o formato, não uma saída real):

```text
<![LOG[[1200] Warning threshold reached at 120.3 h of uptime.]LOG]!><time="09:41:07.512-180" date="12-12-2026" component="RebootManager.Service" context="" type="1" thread="12" file="">
```

Proteções do formato:

* Caracteres de controle viram espaços e os marcadores do CMTrace são neutralizados, para que uma mensagem **nunca consiga forjar** uma entrada de log.
* Cada mensagem é truncada em 4096 caracteres.

## Níveis

`LogLevel` (política *Configurar o Nível de Log*):

| Valor | Nível | O que entra |
|---|---|---|
| 0 | Error | Somente erros |
| 1 | Warning | Erros e avisos |
| 2 | Information (padrão) | Mais eventos normais do ciclo |
| 3 | Verbose | Detalhes de depuração |

`DiagnosticMode = 1` (*Habilitar o Modo de Diagnóstico*) força o nível **Verbose** e grava a última decisão do motor em `C:\ProgramData\Jornada365\RebootManager\Diagnostics\last-decision.json` a cada decisão, para suporte. Use por pouco tempo: o log cresce mais depressa.

## Rotação e retenção

| Política | Padrão | Faixa | Efeito |
|---|---|---|---|
| `MaxLogSizeMB` | 5 | 1 a 100 | Ao passar do tamanho, o arquivo atual vira `<nome>-<aaaaMMddHHmmss>.lo_` (como no Intune Management Extension) e um novo arquivo é iniciado. |
| `LogRetentionDays` | 30 | 1 a 365 | Arquivos `.lo_` mais antigos que isso são apagados. A limpeza ocorre na rotação e a cada 12 horas. |

Os logs dos scripts (Install, Repair, Diagnostics) giram em 2 MB e mantêm até três arquivos antigos.

## Log de Eventos do Windows

* **Log:** Aplicativo. **Origem:** `Jornada365-RebootManager`, registrada pelo `Install.ps1`.
* O **ID do evento** é o mesmo do log em arquivo, e o tipo (informação, aviso, erro) segue o nível.
* `EventLogEnabled` (padrão habilitado) liga e desliga o envio. Eventos **Verbose** nunca vão para o Log de Eventos.
* O Log de Eventos recebe apenas os eventos do motor e do ciclo de vida do serviço, **não** todas as linhas do arquivo: veja em [IDs de evento](IDs-de-Evento) quais eventos são gravados só em arquivo.
* O envio ao Log de Eventos não é filtrado por `LogLevel`. Se a origem estiver ausente ou o log estiver cheio, o evento fica só no arquivo.
* A desinstalação remove a origem somente com `-RemoveAllData`.

Para consultar:

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Jornada365-RebootManager' } -MaxEvents 50
```

## Como ler os logs

| Pergunta | Onde olhar |
|---|---|
| Por que o dispositivo não reiniciou? | `Service.log`: eventos 1400, 1401 (exceções), 1010 e 1011 (boot aceito ou não), 1500 a 1502 |
| A política foi aplicada? | `Policy.log`: eventos 1100 a 1102 e os problemas listados |
| O usuário viu a notificação? | Eventos 1200 a 1204 e `UI.log` |
| A instalação falhou? | `Install.log` e o log do Intune Management Extension |
| A reinicialização foi solicitada? | Eventos 1600 a 1604 |

Veja [Solução de problemas](Solucao-de-Problemas) para árvores de decisão e [Status e relatórios](Status-e-Relatorios) para o estado atual.

## Veja também

* [IDs de evento](IDs-de-Evento)
* [Exportando diagnósticos](Exportando-Diagnosticos)
* [Referência de políticas](Referencia-de-Politicas)
