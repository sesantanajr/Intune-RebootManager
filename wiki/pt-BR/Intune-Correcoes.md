# Intune: Correções (Remediations)

English: [Intune Remediations](Intune-Remediations)

O repositório inclui dois pares de scripts de detecção e correção para o recurso **Remediations** do Intune (em português, "Correções"): um para a **saúde do produto** e outro para dispositivos **vencidos**. Esta página explica o que cada par faz, os requisitos de licença e de execução e como configurá-los. **Nenhum script de Remediations reinicia o computador**, em nenhuma circunstância: a orientação da Microsoft é que Remediations não reiniciem dispositivos, e o produto decide a reinicialização somente pela política.

> **Ainda não validado no Intune.** Os scripts rodaram no runner do CI, mas a implantação pelas Remediations do Intune ficou bloqueada no tenant de documentação (verificação de licença do Windows desligada); veja o [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md). O passo 5 do [Guia de implantação](Implantacao-no-Intune-Passo-a-Passo) mostra onde criá-las.

## Requisitos

| Requisito | Detalhe |
|---|---|
| Licença | Windows Enterprise E3 ou E5, Education A3 ou A5, ou Windows Virtual Desktop Access (VDA). É uma exigência da Microsoft para Remediations. Confirme na documentação atual. |
| Execução | Como SYSTEM (não use as credenciais do usuário conectado). |
| Arquitetura | Habilite "Executar script no PowerShell de 64 bits". Os scripts leem o registro de 64 bits. |
| Verificação de assinatura | Não (os scripts não são assinados). |
| PowerShell | Windows PowerShell 5.1; os scripts são ASCII puro e autocontidos (cada arquivo funciona sozinho). |
| Saída | O Intune guarda até 2048 caracteres da saída padrão. Os scripts escrevem **uma linha**; a de saúde limita o texto a 2000 caracteres. |
| Códigos de saída | `0` = sem problema (detecção) ou sucesso (correção); `1` = problema encontrado (detecção) ou falha (correção). |
| Produto instalado | Os pares dependem do app Win32 já implantado (veja [Intune: app Win32](Intune-App-Win32)). |

Os arquivos estão na pasta `Remediations` do `Intune-RebootManager-<versão>-Intune-files.zip` da [versão mais recente](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) (e em `scripts\Remediations` no repositório, ou em `out\intune-<rid>` se você compilar). Como não há agendamento embutido, o Intune define a frequência na atribuição.

## Par 1: saúde do produto

| Arquivo | Função |
|---|---|
| `Detect-RebootManagerHealth.ps1` | Somente leitura. Procura problemas e imprime uma linha. |
| `Remediate-RebootManagerHealth.ps1` | Restaura o serviço sem reinstalar. |

### Detecção

O script relata **problema** (código 1) quando encontra qualquer um destes itens:

| Texto na saída | Condição |
|---|---|
| `missing RebootManager.Service.exe` ou `missing RebootManager.UI.exe` | Binário ausente em `Program Files\Jornada365\RebootManager`. |
| `service not installed` | O serviço `J365RebootManager` não existe. |
| `service disabled` | Tipo de início desabilitado. |
| `service <estado>` | O serviço não está em execução (por exemplo, `service Stopped`). |
| `no evaluation for N.N h` | O serviço está em execução, mas não publica uma avaliação há mais de 2 horas (`LastEvaluationUtc`). |
| `policy invalid` | `PolicyValid` diferente de 1 no status publicado. |
| `no status published (ComplianceReporting disabled or service starting)` | O serviço está em execução, mas não há chave `Status`. |

A saída é `Reboot Manager unhealthy: <lista separada por ponto e vírgula>` ou `Reboot Manager healthy.` O último item **depende de `ComplianceReporting`**: com essa política desabilitada, o produto não publica o status e a detecção sempre relata problema. Se você desabilita o relatório local de conformidade, não use este par sem ajustar o script, ou considere a falha esperada. Veja [Status e relatórios](Status-e-Relatorios).

### Correção

O script de correção executa, nesta ordem:

1. Se `RebootManager.Service.exe` não existe, imprime `Reboot Manager files are missing: redeploy the Win32 app (no action taken).` e termina com 1. **Nunca baixa nem instala o produto.**
2. Se o serviço não existe, executa `Scripts\Repair.ps1` (instalado com o produto) e confere de novo; se ainda não existir, termina com 1.
3. Se o tipo de início estiver desabilitado, restaura `delayed-auto`.
4. Reaplica as ações de recuperação do serviço (reinício após 1 minuto, 1 minuto e 5 minutos; reinicia a contagem de falhas após 24 horas).
5. Se o serviço não estiver em execução, inicia-o e aguarda até 60 segundos.

Resultado: `Reboot Manager remediation: <ações>` com código 0, ou uma mensagem de falha com código 1. O script **não altera políticas** e **não resolve** `policy invalid` nem `no evaluation`: esses casos exigem investigação (veja [Solução de problemas](Solucao-de-Problemas)).

## Par 2: dispositivos vencidos

| Arquivo | Função |
|---|---|
| `Detect-RebootCompliance.ps1` | Somente leitura. Relata `1` quando a conformidade publicada é `Overdue`. |
| `Remediate-RebootCompliance.ps1` | Pede ao serviço que reavalie agora. **Não reinicia.** |

### Detecção

* Com o status publicado pelo serviço, imprime uma linha como `Compliance=<valor>; UptimeHours=<n>; Stage=<estágio>; Mode=<modo>; Deadline=<UTC>; Snoozes=<usados>/<restantes>; PendingUpdateRestart=<0|1>` e retorna 1 somente quando `Compliance` é `Overdue`. `Compliant` e `WarningPeriod` retornam 0.
* **Sem o status** (produto não instalado ou relatório desabilitado), usa o horário de boot do sistema operacional contra `MaximumUptimeHours` da política (168 quando não configurado) e imprime uma nota de que o Fast Startup pode impedir que o uptime do Windows seja zerado em desligamentos.
* Em caso de erro do próprio script, retorna 0 (não gera falso positivo).

### Correção

Executa `RebootManager.Diagnostics.exe reevaluate`, que pede ao serviço que releia a política e avalie imediatamente, de modo que o usuário receba o lembrete atual. Mensagens: `Re-evaluation requested; the user is reminded according to the policy. No restart was performed by this script.` (código 0) ou uma das falhas (código 1): produto não instalado, serviço parado ou solicitação recusada. **A reinicialização, se ocorrer, é decidida pelo serviço de acordo com a política** (prazo, adiamentos, contagem final) e não por esta correção. Se a política estiver em auditoria ou somente notificar, nada reinicia.

## Configurar no Intune

1. Em *Dispositivos > Scripts e correções* (nome do menu conforme o portal; verifique a versão atual), crie uma **correção** (script package).
2. Selecione o script de detecção e o de correção do par.
3. Marque: executar com credenciais de usuário = **Não**; impor verificação de assinatura = **Não**; executar em PowerShell de 64 bits = **Sim**.
4. Atribua ao grupo de dispositivos e defina a frequência (diária costuma bastar para a saúde; o repositório não define uma recomendação).
5. Acompanhe o relatório: a coluna de saída mostra a linha impressa pelo script.

Comece pelo par de saúde, em um grupo piloto. Use o par de dispositivos vencidos somente depois de a política estar em notificação ou imposição; em auditoria, `Compliance` ainda é calculado, mas o usuário não vê nenhum lembrete. Veja [Estratégia de implantação](Estrategia-de-Implantacao).

## Segurança

Um teste Pester de análise estática, aplicado a todos os scripts do repositório, falha se algum comando casar com `Restart-Computer`, `Stop-Computer`, `shutdown` com `/r`, `/s`, `/f` ou `/g`, `Set-ExecutionPolicy`, `Add-MpPreference`, `Set-MpPreference`, `Invoke-Expression`, `Invoke-WebRequest`, `Start-BitsTransfer`, downloads, `AbortSystemShutdown` ou `wuauserv`. Esse teste é uma verificação estática da árvore de sintaxe, não substitui revisão nem teste em Windows. Veja [Testes e simulação](Testes-e-Simulacao) e [Modelo de segurança](Modelo-de-Seguranca).

## Veja também

* [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada)
* [Referência dos scripts](Referencia-dos-Scripts)
* [Status e relatórios](Status-e-Relatorios)
