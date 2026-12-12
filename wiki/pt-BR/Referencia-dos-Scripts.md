# Referência dos scripts

English: [Scripts Reference](Scripts-Reference)

O repositório inclui scripts PowerShell para instalar, reparar, detectar, consultar e diagnosticar o produto, além de scripts para o Intune (Remediations e Conformidade personalizada). Esta página lista cada script com a finalidade, os parâmetros, os códigos de saída e o que ele faz ou não faz. **Nenhum script reinicia o computador.** Todos são compatíveis com Windows PowerShell 5.1, usam apenas ASCII e não alteram política de execução, Defender, UAC nem o Windows Update.

## Onde ficam

| Origem no repositório | Onde o script fica depois da compilação |
|---|---|
| `scripts\Install\` (Install, Uninstall, Repair, Detect) | `out\package-<rid>` (Install, Uninstall e Repair) e `out\intune-<rid>` (Detect carimbado com a versão) |
| `scripts\Common\RebootManager.Common.psm1` | `Scripts\` do pacote; módulo compartilhado dos scripts de instalação e das ferramentas |
| `scripts\Tools\` (cinco ferramentas) | `Scripts\` do pacote e, depois de instalado, `C:\Program Files\Jornada365\RebootManager\Scripts` |
| `scripts\Remediations\` e `scripts\Compliance\` | `out\intune-<rid>`; **não** são instalados no dispositivo, só enviados ao Intune |

`Install.ps1` copia também `Uninstall.ps1`, `Repair.ps1` e `manifest.json` para a pasta `Scripts` instalada. Veja [Compilando o código](Compilando-o-Codigo).

## Regras comuns

* Os scripts de instalação (`Install`, `Uninstall`, `Repair`) se relançam em um processo de 64 bits (`SysNative`) quando iniciados em um de 32 bits.
* Os registros dos scripts de instalação e das ferramentas de suporte usam o formato CMTrace: `J365-RebootManager-Install.log` (Install e Uninstall), `-Repair.log` (Repair e Reset-State) e `-Diagnostics.log`, na pasta de logs do Intune Management Extension quando ela existe e, caso contrário, em `C:\ProgramData\Jornada365\RebootManager\Logs`. Cada arquivo gira ao passar de 2 MB, com até três arquivos antigos. Veja [Registros de log](Registros-de-Log).
* Os scripts que alteram o sistema pedem administrador ou SYSTEM e dão suporte a `-WhatIf` quando aplicável.

## Instalação e manutenção

### Install.ps1

Instala ou atualiza o produto a partir do pacote.

| Item | Detalhe |
|---|---|
| Parâmetros | `-NoStart` (não inicia o serviço no fim) |
| Códigos de saída | `0` sucesso, `1` falha, `1603` verificação do pacote falhou |
| Ações | Verifica o `manifest.json` (SHA-256 de cada arquivo); para serviço e agentes; copia em pasta temporária e renomeia; cria pastas de dados e permissões; copia imagens de identidade; registra a origem de eventos e o serviço; grava a chave do produto; inicia o serviço |
| Nunca faz | Reiniciar o computador; alterar política, Defender, UAC, política de execução ou Windows Update |

Detalhes e uso no Intune: [Intune: app Win32](Intune-App-Win32).

### Uninstall.ps1

| Item | Detalhe |
|---|---|
| Parâmetros | `-RemoveAllData` (remove também logs, diagnósticos e a origem de eventos) |
| Códigos de saída | `0` sucesso, `1` falha |
| Remove | Serviço, agentes, atalho do menu Iniciar, binários, estado e cache, chave do produto (inclusive `Status`) |
| Mantém | A política (`HKLM\SOFTWARE\Policies\Jornada365\RebootManager`) e, sem `-RemoveAllData`, os logs, os diagnósticos e a origem de eventos. A chave `HKCU` do AppUserModelID também não é removida |

Veja [Atualização e desinstalação](Atualizacao-e-Desinstalacao).

### Repair.ps1

Recria as pastas de dados e permissões, registra de novo a origem de eventos e o serviço (caminho, início automático com atraso e ações de recuperação) e inicia o serviço. Mantém o estado do ciclo. Códigos: `0` reparado ou saudável, `1` falha, `2` binários ausentes ou produto não instalado (reimplante o app Win32). Não reinstala nem baixa arquivos.

### Detect.ps1

Script de detecção do app Win32. Termina sempre com 0 e escreve `Jornada 365 Reboot Manager <versão> detected.` quando o serviço, os binários e a versão do registro (igual ou superior à versão carimbada) estão presentes. Sem saída, o Intune considera o app não detectado. Use o `Detect.ps1` de `out\intune-<rid>`.

## Ferramentas de suporte

Instaladas em `C:\Program Files\Jornada365\RebootManager\Scripts`. Execute em PowerShell 5.1.

| Script | Finalidade | Parâmetros | Saída |
|---|---|---|---|
| `Get-Status.ps1` | Mostra instalação, serviço, ciclo, prazo, adiamentos e conformidade lidos do status publicado no registro, além do uptime do Windows (`OsUptimeHours`) para comparação. Somente leitura. | `-AsJson` (JSON comprimido em vez de objeto) | `0` lido, `2` não instalado |
| `Get-Configuration.ps1` | Lista os valores de política configurados no registro (visão de 64 bits). Somente leitura. | `-Effective` (executa `effective-policy` e mostra todos os valores com padrões) | `0` sucesso, `1` erro |
| `Test-Configuration.ps1` | Valida a política do registro ou um arquivo de exemplo com o validador do produto (`validate-policy`). Somente leitura. | `-File` (JSON de `examples/Policies`), `-DiagnosticsPath` (caminho do `RebootManager.Diagnostics.exe`) | `0` válida, `1` inválida ou erro |
| `Export-Diagnostics.ps1` | Reúne logs, status, política, configuração do serviço, eventos e estado em um ZIP, anonimizado por padrão. | `-NoAnonymize`, `-OutputDirectory` | `0` sucesso, `1` falha |
| `Reset-State.ps1` | Uso de suporte: para o serviço, move `state.json` e o backup para `Diagnostics` (com sufixo `.reset-<data e hora>`) e inicia o serviço. O novo ciclo parte do boot atual, com a carência da primeira instalação e o aviso mínimo, de modo que **nunca** causa reinicialização imediata. A política não muda. | `-Force` (sem confirmação), `-WhatIf` | `0` sucesso, `1` falha |

Veja [Exportando diagnósticos](Exportando-Diagnosticos), [CLI de diagnóstico](CLI-de-Diagnostico) e [Status e relatórios](Status-e-Relatorios).

## Intune: Correções (Remediations)

Executar como SYSTEM, em 64 bits, com saída de uma linha (limite do Intune: 2048 caracteres). Veja [Intune: Correções](Intune-Correcoes).

| Script | Finalidade | Saída | Código |
|---|---|---|---|
| `Detect-RebootManagerHealth.ps1` | Verifica binários, serviço, última avaliação (mais de 2 horas parada) e política válida | `Reboot Manager healthy.` ou `Reboot Manager unhealthy: <problemas>` | `1` = problema |
| `Remediate-RebootManagerHealth.ps1` | Restaura o início automático com atraso, as ações de recuperação e inicia o serviço; chama `Repair.ps1` se o serviço não existir. Nunca reinstala nem baixa nada | `Reboot Manager remediation: <ações>` | `0` ok, `1` falha |
| `Detect-RebootCompliance.ps1` | Relata `Compliance`, uptime, estágio, modo, prazo e adiamentos; falha quando `Compliance = Overdue`. Sem status, compara o uptime do Windows com `MaximumUptimeHours` | Uma linha de campos | `1` = vencido |
| `Remediate-RebootCompliance.ps1` | Executa `RebootManager.Diagnostics.exe reevaluate`. **Não reinicia** | `Re-evaluation requested; ...` | `0` ok, `1` falha |

## Intune: Conformidade personalizada

| Arquivo | Finalidade |
|---|---|
| `Discovery-RebootCompliance.ps1` | Imprime uma linha de JSON comprimido com `RebootManagerInstalled`, `ServiceRunning`, `PolicyValid`, `WithinMaximumUptime`, `UptimeHours`, `ComplianceState` e `ManagementMode`. Lê o registro na visão de 64 bits |
| `RebootCompliance.json` | Três regras (`IsEquals` `Boolean` `true`) sobre `RebootManagerInstalled`, `ServiceRunning` e `WithinMaximumUptime`, com textos `en_US` |

Veja [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada).

## Scripts de compilação

| Script | Finalidade |
|---|---|
| `build\Build.ps1` | Executa os testes unitários e publica Service, Diagnostics e UI autossuficientes em `out\<rid>\bin`. Parâmetros: `-Runtime`, `-Configuration`, `-SkipTests`, `-Version`, `-OutputRoot` |
| `build\Build-IntunePackage.ps1` | Monta `out\package-<rid>` e `out\intune-<rid>`; com `-IntuneWinAppUtilPath`, gera o `.intunewin`. Parâmetros: `-Runtime`, `-OutputRoot`, `-Version`, `-AssetsPath`, `-IntuneWinAppUtilPath` |

Veja [Compilando o código](Compilando-o-Codigo).

## Garantias verificadas por teste

O teste Pester de análise estática (`tests/Pester/Scripts.Static.Tests.ps1`) falha se um script do repositório tiver erro de sintaxe, caracteres fora de ASCII, ausência de ajuda com `.SYNOPSIS`, operadores exclusivos do PowerShell 7 ou um comando que case com a lista proibida (reinicialização, alterações de segurança, downloads, `AbortSystemShutdown`, `wuauserv`). Isso é uma verificação estática: não executa os scripts em um dispositivo. Veja [Testes e simulação](Testes-e-Simulacao).

## Veja também

* [Intune: app Win32](Intune-App-Win32)
* [Solução de problemas](Solucao-de-Problemas)
* [Modelo de segurança](Modelo-de-Seguranca)
