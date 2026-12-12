# Solução de problemas

English: [Troubleshooting](Troubleshooting)

Esta página reúne os sintomas mais comuns, as causas prováveis (derivadas do comportamento do código) e como confirmar cada uma com os comandos e logs do produto. Comece pelas verificações básicas e, se não resolver, exporte os diagnósticos. Nenhum comando desta página reinicia o computador.

## Verificações básicas

Em um PowerShell elevado no dispositivo:

```powershell
Get-Service J365RebootManager
$cli = "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe"
& $cli status
& $cli validate-policy
& "$env:ProgramFiles\Jornada365\RebootManager\Scripts\Get-Status.ps1"
```

| Resultado | Significa |
|---|---|
| Serviço `Running`, `status` responde | O serviço está ativo; veja `Mode`, `Stage` e `Deferral`. |
| `status` retorna código 2 e mostra o último status | O serviço não responde (parado, iniciando ou pipe indisponível). |
| `Result: INVALID` | Política inválida: nenhuma reinicialização automática. Veja os problemas listados e o `Policy.log`. |
| `Mode = AuditOnly` | Modo de auditoria (padrão): nada é exibido nem reiniciado. |

Logs: veja [Registros de log](Registros-de-Log). Eventos: [IDs de evento](IDs-de-Evento).

## O usuário não vê nenhuma notificação

| Causa provável | Como confirmar | O que fazer |
|---|---|---|
| Modo de auditoria (padrão) | `Mode = AuditOnly` ou `AuditMode = 1` | Mude para notificar quando estiver pronto ([Estratégia de implantação](Estrategia-de-Implantacao)). |
| Ainda não atingiu o limite de aviso | `Stage = None`; `UptimeHours` menor que `WarningThresholdHours` (padrão 120 h) | Esperado. Nenhum agente é iniciado antes do aviso. |
| Produto desativado | `Enabled = 0` ou `Mode = Disabled` | Habilite a política. |
| Fim de semana pausado | `WeekendBehavior = 1` em sábado ou domingo | Esperado. |
| Lembrete retido por apresentação, tela cheia ou reunião | Log `UI`: "Reminder held in this session..." | Esperado abaixo do estágio Critical. |
| Agente não iniciado | Evento 2101 ("Run Repair.ps1") ou ausência de 2100 | Execute `Repair.ps1`; confira se `RebootManager.UI.exe` existe. O serviço tenta de novo a cada 2 minutos por sessão. |
| Sessão não elegível | `SharedDeviceBehavior = 1` e a sessão não é o console | Veja [Dispositivos compartilhados](Dispositivos-Compartilhados). |
| Toast silenciado pelo Windows | Assistente de foco ou Não incomodar ativos (não detectável) | Veja [Notificações](Notificacoes); use `ToastAndDialog` ou `DialogOnly`. A contagem final sempre usa a janela. |
| Toast falhou | Evento 1202 | Verifique o atalho do menu Iniciar (`ShortcutPath` na chave do produto) e se `ToastFallback` permite a janela. |

## O dispositivo não reiniciou no prazo

| Causa provável | Como confirmar | O que fazer |
|---|---|---|
| Não está em modo de imposição | `Mode` diferente de `MandatoryRestart`, `GracefulRestart` ou `ForceRestartAfterCountdown` | Exige `ManagementMode = 2`, `MandatoryRestart = 1` e `AuditMode = 0` ([Modos de reinicialização](Modos-de-Reinicializacao)). |
| Política inválida | `PolicyValid = 0`, evento 1101 | Corrija a política; use `validate-policy`. |
| Exceção ativa | `Deferral = Exception:...`, eventos 1400 | Esperado até o orçamento acabar (evento 1401). Veja [Exceções e adiamentos automáticos](Excecoes). |
| Calendário de manutenção | `Deferral = MaintenanceWindow`, `ActiveHours` ou `Weekend` | Ajuste a janela ou `DeadlinePrecedence` ([Janelas de manutenção](Janelas-de-Manutencao)). |
| Esperando usuário | `Deferral = WaitingForUserSession` | `NoUserBehavior = 1`; espera o logon. |
| Carência ou aviso mínimo | Eventos 1014; instalação recente | Pisos do prazo ([Prazos e contagem final](Prazos-e-Contagem-Final)). |
| Proteção contra loop | Evento 1603, `Deferral = RebootLoopProtection` | Bloqueio de 24 horas; investigue por que as reinicializações anteriores ocorreram. |
| Tentativas esgotadas | `State = RestartPending`, evento 1602 | Aplicativos podem ter bloqueado; veja a mensagem do 1602. |
| Boot inconclusivo | Evento 1900 | Corrija a leitura dos eventos de boot ou do Log do Sistema. |
| Windows já estava desligando | Evento 1604 | Esperado. |

## O computador reiniciou sem aviso

1. Procure os eventos 1500, 1501 e 1600 e 1601 no log do produto: se existirem, a reinicialização foi do Reboot Manager, após a contagem final.
2. Se não existirem, a causa é outra: Windows Update, Intune, Configuration Manager, o usuário ou uma falha. O produto não os cancela. Veja o evento 1074 do log Sistema e o `events-boot.txt` de um diagnóstico exportado.
3. Confira `ManagementMode`, `MandatoryRestart` e `AuditMode` no dispositivo e no perfil do Intune ou GPO: um perfil de imposição aplicado a um grupo errado é a causa mais provável de uma reinicialização do produto inesperada.

## O uptime não zera depois de "Desligar"

* Com o **Fast Startup**, o desligamento hiberna a sessão do kernel: o próximo boot é *híbrido*. Por padrão ele **não** reinicia o ciclo (`AcceptHybridShutdown = 0`). O evento 1011 explica. Veja [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup).
* Uma reinicialização sempre cria uma nova sessão de kernel.
* Se o evento 27 do Kernel-Boot (não documentado oficialmente) não está legível, o Fast Startup não é reconhecido: resultado conservador.
* Com `AcceptFullShutdown = 0`, um desligamento completo também não zera o ciclo.

## Política

| Sintoma | Verificar |
|---|---|
| A política do Intune não chega | Perfil atribuído a **dispositivos**? Dispositivo sincronizado? `Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'` |
| A importação do ADMX falha | Foi enviado o ADML pt-BR? Arquivo maior que 1 MB? Namespace em uso? Veja [Intune: importação de ADMX](Intune-Importacao-ADMX). |
| `INVALID` | O `validate-policy` e o `Policy.log` listam cada valor (fora da faixa, tipo errado, sequência não decrescente, horário inválido etc.). |
| GPO não aparece | ADMX na raiz e ADML na subpasta do idioma do Central Store ([Implantação via Group Policy](Implantacao-via-Group-Policy)). |
| Mudança não refletida | O serviço relê a política cerca de 3 segundos depois da mudança; confirme o hash em `validate-policy` e o evento 1102. |

## Serviço e instalação

| Sintoma | Causa e ação |
|---|---|
| Serviço parado | Procure o evento 1001 e o `Service.log`. Execute `Repair.ps1` ou a correção de saúde ([Intune: Correções](Intune-Correcoes)). O serviço tem ações de recuperação (reinício após 1 minuto, 1 minuto e 5 minutos). |
| `Install.ps1` termina com 1603 | O `manifest.json` não confere com os arquivos: pacote adulterado ou incompleto. Baixe o `.intunewin` de novo, confira com o `SHA256SUMS.txt` (`Get-FileHash <arquivo> -Algorithm SHA256`) e envie outra vez. |
| `Install.ps1` termina com 1 | Veja `J365-RebootManager-Install.log`: o serviço não parou em 60 segundos, direitos insuficientes etc. |
| O Intune mostra "não detectado" | Use o `Win32-app\Detect.ps1` da mesma versão do `.intunewin` (versão carimbada), execute-o como 64 bits e confira `Version` em `HKLM\SOFTWARE\Jornada365\RebootManager`. |
| O Intune mostra o app como "Not applicable" | Pacote x64 em um dispositivo Arm, ou Windows abaixo da versão mínima. Use o pacote ARM64 nos dispositivos Arm e confira os requisitos do app. |
| Estado recuperado | Evento 1700: o estado do ciclo foi restaurado de um backup ou recriado. Um novo ciclo começa com a carência da primeira instalação. |
| Mudança de relógio | Evento 1012. Os prazos usam relógio monotônico e não se movem; só a hora exibida muda. |

## Identidade visual

| Sintoma | Causa e ação |
|---|---|
| Aparece a imagem interna em vez da sua | Evento 2200 no `Service.log` traz o motivo: arquivo ausente, formato ou tamanho inválidos, host fora da lista, recurso remoto desabilitado (`AllowRemoteBranding = 0`) ou SHA-256 diferente. Veja [Identidade visual](Identidade-Visual). |
| Cor não aplicada | Valor fora do formato `#RRGGBB`, ou alto contraste do Windows ativo (que prevalece). |
| Texto com `{Variavel}` literal | Nome de variável desconhecido ou com maiúsculas diferentes ([Variáveis de mensagem](Variaveis-de-Mensagem)). |

## Coletar informações para suporte

1. Exporte os diagnósticos: [Exportando diagnósticos](Exportando-Diagnosticos).
2. Se precisar de mais detalhe, habilite `DiagnosticMode` por pouco tempo (nível Verbose e `last-decision.json`), reproduza e exporte de novo.
3. Em uma instalação via Intune, veja também `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs`.
4. Abra uma issue no repositório com a versão, o ZIP anonimizado e o que era esperado; para vulnerabilidades, use o relato privado ([Modelo de segurança](Modelo-de-Seguranca)).

## Veja também

* [Perguntas frequentes](Perguntas-Frequentes)
* [Limitações conhecidas](Limitacoes-Conhecidas)
* [CLI de diagnóstico](CLI-de-Diagnostico)
