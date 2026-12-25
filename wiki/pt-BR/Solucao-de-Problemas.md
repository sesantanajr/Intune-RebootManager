# Solução de problemas

English: [Troubleshooting](Troubleshooting)

Comece pelas primeiras verificações: na maioria dos casos elas já dizem a causa. Depois procure o sintoma. Nenhum comando desta página reinicia o computador, e só os marcados como *reparo* mudam alguma coisa.

## Primeiras verificações

```powershell
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" status
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" validate-policy
```

| O que aparece | O que significa |
|---|---|
| `Automatic restart: yes, …` | Este computador será reiniciado no prazo, ou antes, depois do último adiamento |
| `Automatic restart: no (AuditMode = 1, …)` | As configurações entre parênteses impedem a reinicialização |
| `Mode: AuditOnly` | O produto só observa: sem lembretes e sem reinicializações. É o padrão |
| `Deferral: …` | O que está segurando a reinicialização agora (tabela [abaixo](#o-computador-não-reiniciou)) |
| `Service not reachable`, código 2 | O serviço está parado, iniciando ou travado. Aparece o último status conhecido |
| `Result: INVALID` | Há um valor errado. As linhas acima dizem qual. Os lembretes continuam com a última política válida; nada reinicia automaticamente |

Mais detalhes estão no log `J365-RebootManager-Service.log` ([Registros de log](Registros-de-Log)) e no log de eventos de Aplicativo, origem `Jornada365-RebootManager` ([IDs de evento](IDs-de-Evento)).

## Instalação

| Sintoma | Causa | O que fazer |
|---|---|---|
| Código 1603 | Um arquivo do pacote não confere com o `manifest.json` | Baixe o `.intunewin` de novo, compare com o `SHA256SUMS.txt` e envie outra vez |
| Código 1618 | Outra instalação do produto está em andamento, ou há um arquivo ou o serviço em uso | Nada: o Intune tenta de novo |
| Código 1633 | Windows, arquitetura, .NET Framework ou espaço em disco sem suporte | O log de instalação diz o motivo ([Requisitos](Requisitos)) |
| Código 1638 | Há uma versão mais nova instalada | Use o pacote mais novo, ou `-AllowDowngrade` de propósito ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)) |
| Código 1 | Qualquer outra coisa, por exemplo o novo serviço não respondeu | Leia o `J365-RebootManager-Install.log`. A versão anterior está de volta e funcionando |
| Há um arquivo `RebootManager.undo` ao lado da pasta de instalação | Uma instalação foi interrompida, por exemplo por falta de energia | Nada: a próxima instalação ou a correção de saúde traz a versão anterior de volta ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)) |
| O Intune diz *not detected* depois de uma instalação bem-sucedida | Script de detecção e pacote de versões diferentes, ou o serviço foi removido | Use o `Detect.ps1` e o `.intunewin` da mesma release ([Intune: app Win32](Intune-App-Win32)) |
| O Intune diz *Not applicable* | Os requisitos do app excluem o dispositivo | Selecione x64 **e** ARM64, e Windows 10 1809 como mínimo. Um só pacote atende aos dois |

## O serviço

| Sintoma | Causa | O que fazer |
|---|---|---|
| Serviço parado ou desabilitado | Alguém o parou, ou ele terminou por erros repetidos (evento 1002) | *Reparo:* execute o `Repair.ps1`. A correção de saúde do Intune faz isso por você ([Intune: Correções](Intune-Correcoes)) |
| O serviço está em execução, mas não responde | Travou ou ainda está iniciando | Espere um minuto; depois, *reparo:* o `Repair.ps1` o reinicia |
| `Repair.ps1` termina com 2 | Não instalado, ou arquivos de programa ausentes ou danificados | Implante o app de novo |
| Evento 1002 | Uma avaliação falhou. O serviço tenta de novo; após cinco falhas seguidas ele termina e o Windows o inicia outra vez | O evento contém o erro. Por favor, [relate](https://github.com/sesantanajr/Intune-RebootManager/issues) |
| Evento 1700 | O arquivo com o ciclo estava danificado | Nada: o backup é usado, ou começa um ciclo novo com a carência da primeira instalação |
| Não há chave de status no registro | `ComplianceReporting = 0`, ou ainda não houve avaliação | Esperado. O `status` pergunta direto ao serviço |

## A política

| Sintoma | Causa | O que fazer |
|---|---|---|
| `Get-Configuration.ps1` não lista nada | O perfil não chegou, ou está atribuído a usuários | Atribua a **dispositivos** e sincronize ([Intune: importação de ADMX](Intune-Importacao-ADMX)) |
| `PolicyValid = 0`, evento 1101; estado `PolicyError`, ou `AuditOnly` quando ainda não houve uma política válida | Um valor tem o tipo errado ou está fora da faixa, ou há valores que se contradizem (por exemplo, o limite de aviso não é menor que o tempo máximo) | O `validate-policy` diz qual. Corrija o perfil |
| Modo `AuditOnly`, mas você quer reinicializações, `PolicyValid = 1` | `AuditMode` ainda é 1. *Not configured* não o desliga: defina *Enable Audit Mode* como **Disabled** | [Modos de reinicialização](Modos-de-Reinicializacao) |
| Modo `NotifyOnly`, mas `ManagementMode = 2` | `MandatoryRestart` não é 1 | Habilite *Enable Mandatory Restart* |
| Uma configuração não tem efeito | Nome ou tipo errado. Valores desconhecidos são ignorados com um aviso no `J365-RebootManager-Policy.log` | Compare com a [Referência de políticas](Referencia-de-Politicas) |
| A importação do ADMX falha | ADML em português, ou namespace em uso | [Intune: importação de ADMX](Intune-Importacao-ADMX#problemas) |

## Os usuários não veem lembretes

| Sintoma | Causa | O que fazer |
|---|---|---|
| Nada, modo `AuditOnly` ou `Disabled` | É assim por projeto | Avance para *Lembrar* ([Estratégia de implantação](Estrategia-de-Implantacao)) |
| Nada ainda, estado `Monitoring` ou `Snoozed` | O primeiro lembrete vem após 120 horas por padrão, ou há um adiamento em curso | Esperado |
| A notificação aparece só na central de notificações | *Não incomodar* está ligado. O Windows não informa isso aos programas | `NotificationMode` 1 ou 2 também abre a janela. A contagem final sempre abre ([Notificações](Notificacoes)) |
| O lembrete espera durante uma apresentação, uma reunião ou um aplicativo em tela cheia (este só com `DeferDuringFullScreen = 1`) | É assim por projeto, até as últimas quatro horas antes do prazo | [Exceções e adiamentos automáticos](Excecoes) |
| Sem lembretes no sábado e no domingo | `WeekendBehavior = 1` | [Janelas de manutenção](Janelas-de-Manutencao) |
| Evento 2101 | O agente não pôde ser iniciado na sessão, ou não responde | *Reparo:* `Repair.ps1`. O serviço tenta de novo a cada dois minutos. Veja também se outro software de segurança bloqueia o `RebootManager.UI.exe` |
| Uma mensagem simples do Windows, com um botão OK, diz a que horas o computador reinicia | Nenhum agente respondeu durante a contagem final, então o próprio Windows avisou o usuário (evento 2101) | O mesmo que para o evento 2101 |
| Só um de vários usuários vê os lembretes | `SharedDeviceBehavior = 1`: só quem está na tela do computador | [Dispositivos compartilhados](Dispositivos-Compartilhados) |
| A janela diz *O serviço está ocupado e não fez nada* | O clique teve de esperar mais de dez segundos, por exemplo porque o computador está muito carregado. Também não acontece nada mais tarde | Tente de novo em um minuto. Se continuar, *reparo:* `Repair.ps1` |
| A reinicialização que o usuário agendou sumiu, evento 1304 | O prazo agora vem antes daquele horário, por exemplo por causa de uma política nova ou de uma atualização que aguarda reinicialização. Ou a política agora ativa a auditoria ou desativa o produto | Esperado. No primeiro caso os lembretes voltaram, e dá para escolher um horário mais cedo |
| A janela fecha sozinha | Ninguém respondeu por 10 minutos (`IgnoredNotificationTimeoutMinutes`) | Esperado; ela volta. A contagem final fica |

## O computador não reiniciou

A linha `Deferral` na saída do `status` diz o que está segurando:

| Deferral | Significado |
|---|---|
| `MaintenanceWindow`, `ActiveHours`, `Weekend` | O calendário não permite agora ([Janelas de manutenção](Janelas-de-Manutencao)) |
| `Exception:…` | Apresentação, reunião, bateria, aplicativo crítico ou outra exceção, até o orçamento acabar ([Exceções e adiamentos automáticos](Excecoes)) |
| `WaitingForUserSession` | Ninguém está conectado e `NoUserBehavior = 1` |
| `RebootLoopProtection` | Evento 1603: reinicializações automáticas demais em pouco tempo. Elas ficam suspensas por 24 horas. Descubra por que o computador reiniciou tantas vezes |

| Outras causas | Como reconhecer |
|---|---|
| O produto não deve reiniciar este computador | `Automatic restart: no (…)` |
| **Um aplicativo segura a reinicialização** | O evento 1600 diz *accepted by Windows*, mas o computador continua ligado. O Windows espera um aplicativo com trabalho não salvo. Após 10 minutos vem o evento 1602 e, por padrão, uma nova contagem. `RestartBehavior = 2` fecha os aplicativos à força ([Modos de reinicialização](Modos-de-Reinicializacao)) |
| O Windows recusou o pedido | Evento 1602 com o último código de erro. A linha com *Calls:* no `J365-RebootManager-Service.log` traz cada chamada tentada. O erro 1191 nela é normal quando há várias pessoas conectadas: o serviço usa então outra chamada |
| Outro programa ou usuário agendou um desligamento | Evento 1602 com o erro 1190. O serviço tenta de novo depois do intervalo (30 minutos por padrão) e não conta como tentativa. 24 horas depois da primeira recusa, a reinicialização toma o lugar daquele desligamento ([exceção](Limitacoes-Conhecidas): várias pessoas conectadas). O evento 1074 do log **Sistema** diz qual programa e qual usuário. Se alguém agenda desligamentos para fugir da reinicialização, você pode retirar o direito de usuário *Desligar o sistema*: o menu Iniciar deixa de oferecer a reinicialização, mas o *Reiniciar agora* do lembrete continua funcionando |
| O Windows já está desligando | Evento 1604 |
| As tentativas acabaram | Estado `RestartPending`. Os lembretes continuam até a próxima reinicialização. As reinicializações automáticas voltam antes se a política permitir mais tentativas (`RestartRetryLimit`) ou outro comportamento (`RestartBehavior`) |
| Os registros de boot não podem ser lidos | Evento 1900: as reinicializações automáticas esperam até o log Sistema poder ser lido de novo |

A versão 1.0 não conseguia reiniciar um computador com usuário conectado, a menos que os aplicativos fossem fechados à força. Se você vê o evento 1602 com o erro 1191 como única chamada, [atualize](Atualizacao-e-Desinstalacao).

## O computador reiniciou sem que você esperasse

1. Procure o evento **1600** no log de Aplicativo. Ele diz o motivo: *Maximum uptime deadline* (prazo), *All snoozes used* (adiamentos esgotados), *Deadline reached with no user signed in* (prazo sem usuário conectado), *Restart scheduled by the user* (agendada pelo usuário) ou *Restart now by …* (pedida pelo usuário).
2. Não há evento 1600? Então não foi este produto. O evento 1074 do log **Sistema** diz qual programa e qual usuário, por exemplo o Windows Update.
3. Se foi este produto e não deveria ter sido: veja qual perfil dá a este dispositivo `ManagementMode = 2`, `MandatoryRestart = 1` e `AuditMode = 0`.

## O tempo não recomeça depois de desligar

*Desligar* com a Inicialização Rápida mantém o próprio Windows na memória; por isso, não é uma reinicialização. O evento 1011 diz isso. Use *Reiniciar*, ou aceite essas partidas com `AcceptHybridShutdown = 1` ([Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)).

Se uma reinicialização de verdade não foi reconhecida, exporte os diagnósticos: o `events-boot.txt` contém os eventos que o Windows registrou (Kernel-Boot 27, Kernel-General 12, Kernel-Power 41 e 109, User32 1074, EventLog 6008).

## Textos, cores e imagens

| Sintoma | Causa |
|---|---|
| Aparece a imagem interna em vez da sua | O evento 2200 diz o motivo: arquivo ausente, formato, tamanho, host fora da lista ou SHA-256 diferente ([Identidade visual](Identidade-Visual)) |
| Uma cor não é usada | O valor não está no formato `#RRGGBB`, ou o alto contraste do Windows está ligado, e ele prevalece |
| Um texto mostra `{Algo}` | A variável não existe ou está escrita de outro jeito ([Variáveis de mensagem](Variaveis-de-Mensagem)) |

## Relatar um problema

1. Exporte os diagnósticos ([Exportando diagnósticos](Exportando-Diagnosticos)). Nomes de computadores e usuários são trocados. Olhe os arquivos antes de compartilhar.
2. Se precisar de mais detalhes, defina `DiagnosticMode = 1` por pouco tempo, repita o problema e exporte de novo.
3. Abra uma [issue](https://github.com/sesantanajr/Intune-RebootManager/issues) com a versão (`RebootManager.Diagnostics.exe version`), a versão do Windows, o que aconteceu e o que você esperava. Relate vulnerabilidades [em particular](https://github.com/sesantanajr/Intune-RebootManager/security/policy).
