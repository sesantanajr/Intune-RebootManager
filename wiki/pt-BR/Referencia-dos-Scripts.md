# Referência dos scripts

English: [Scripts Reference](Scripts-Reference)

O produto traz scripts do Windows PowerShell para instalação, suporte, Correções (Remediations) e Conformidade personalizada do Intune. **Nenhum deles reinicia o computador** e nenhum altera a política de execução, o Microsoft Defender, o UAC ou o Windows Update. Esta página lista cada script com parâmetros, códigos de saída e arquivo de log.

## Onde ficam

| Local | Conteúdo |
|---|---|
| Pacote do app Win32 (`.intunewin`, ou o `Package.zip` de uma release) | `Install.ps1`, `Uninstall.ps1`, `Repair.ps1`, `Scripts\`, `bin\` e `manifest.json` |
| Instalado: `C:\Program Files\Jornada365\RebootManager\Scripts` | `Uninstall.ps1`, `Repair.ps1`, as ferramentas de suporte, seus dois módulos e `manifest.json` |
| `Intune-files.zip` de uma release | `Win32-app\Detect.ps1`, `Remediations\` (quatro scripts), `Compliance\` (script e regras), `ADMX\` |

Cada script traz a própria ajuda, em inglês, por exemplo `Get-Help .\Install.ps1 -Full`.

Todos funcionam no Windows PowerShell 5.1. Quando o Intune os inicia em PowerShell de 32 bits, eles se iniciam de novo no de 64 bits ou leem a visão de 64 bits do registro; por isso, a opção "Executar script como processo de 32 bits" não faz diferença. Onde o App Control ou o AppLocker restringe o PowerShell, os scripts de detecção, de saúde, de tempo sem reiniciar e de conformidade funcionam sem assinatura. Os scripts de instalação e de suporte, e com eles o reparo feito pela correção de saúde, param com uma mensagem e não mudam nada.

## Scripts de instalação

| Script | Parâmetros | Códigos de saída | Log |
|---|---|---|---|
| `Install.ps1` | `-NoStart` instala sem iniciar o serviço (laboratório); `-AllowDowngrade` substitui uma versão mais nova; `-WhatIf` confere o pacote e o computador e não muda nada | 0, 1, 1603, 1618, 1633, 1638 | `J365-RebootManager-Install.log` |
| `Uninstall.ps1` | `-RemoveAllData` remove também logs, diagnósticos, imagens e a origem de eventos; `-Elevate` pede direitos de administrador (usado em Configurações > Aplicativos) | 0, 1, 1602, 1618 | `J365-RebootManager-Install.log` |
| `Repair.ps1` | nenhum | 0, 1, 2, 1618 | `J365-RebootManager-Repair.log` |
| `Detect.ps1` | nenhum | Sempre 0; detectado só quando escreve texto | nenhum |

| Código | Significado | O que o Intune faz |
|---|---|---|
| 0 | Instalado, removido ou reparado (ou nada a remover) | Sucesso |
| 1 | Falhou. Depois de uma instalação que falhou, a versão anterior está de volta e funcionando | Falha; tenta de novo |
| 2 | Só no `Repair.ps1`: não instalado, ou arquivos danificados. Implante o app de novo | Não se aplica |
| 1602 | Só no `Uninstall.ps1 -Elevate`: o usuário recusou os direitos de administrador | Não se aplica |
| 1603 | O pacote está danificado: um arquivo não confere com o `manifest.json` | Falha |
| 1618 | Outra instalação está em andamento, ou há arquivos ou o serviço em uso | Repetição (código padrão do Intune) |
| 1633 | Versão do Windows, arquitetura, .NET Framework ou espaço em disco sem suporte | Falha |
| 1638 | Há uma versão mais nova instalada | Falha |

* **Install.ps1** confere o pacote e o computador e prepara os arquivos novos enquanto a versão instalada continua funcionando. Só então para o serviço, troca os arquivos e inicia a versão nova. A instalação termina quando o novo serviço responde. Se algo falhar antes disso, a versão anterior volta. Se ela for interrompida, a próxima instalação ou o reparo faz isso primeiro. As etapas estão em [Intune: app Win32](Intune-App-Win32) e [Atualização e desinstalação](Atualizacao-e-Desinstalacao).
* **Repair.ps1** traz a versão anterior de volta quando a última instalação foi interrompida. Nos outros casos, compara os arquivos instalados com o `manifest.json`, restaura as permissões, a origem de eventos, o serviço com suas ações de recuperação e a entrada em Configurações > Aplicativos, e inicia o serviço. Um serviço que está em execução mas não responde é reiniciado. O ciclo é mantido.
* **Uninstall.ps1** remove o serviço, os agentes, os programas, o atalho do menu Iniciar, a chave do produto, o ciclo e o cache de imagens. Nunca toca nos valores de política: eles pertencem ao Intune ou à Política de Grupo. Quando outro programa tem um arquivo aberto, todo o resto é removido e o código de saída é 1618.

## Ferramentas de suporte

Execute-as na pasta `Scripts` instalada.

| Script | Parâmetros | Códigos de saída | Direitos |
|---|---|---|---|
| `Get-Status.ps1` | `-AsJson` devolve uma linha de JSON | 0 lido, 2 não instalado | Qualquer usuário |
| `Get-Configuration.ps1` | `-Effective` mostra cada valor como o produto o usa | 0 sucesso, 1 não instalado ou política inválida | Qualquer usuário |
| `Test-Configuration.ps1` | `-File <policy.json>` confere um arquivo em vez do registro; `-DiagnosticsPath <exe>` usa a ferramenta de um pacote ou de uma compilação | 0 válida, 1 inválida ou erro | Qualquer usuário |
| `Export-Diagnostics.ps1` | `-NoAnonymize`, `-OutputDirectory <pasta>` | 0 sucesso, 1 falha | Administrador ou SYSTEM |
| `Reset-State.ps1` | `-WhatIf` mostra o plano; `-Force` dispensa a confirmação | 0 feito ou não confirmado, 1 falha, 1618 instalação em andamento | Administrador ou SYSTEM |

```powershell
Set-Location 'C:\Program Files\Jornada365\RebootManager\Scripts'
.\Get-Status.ps1
.\Get-Configuration.ps1 -Effective
.\Test-Configuration.ps1
.\Export-Diagnostics.ps1
.\Reset-State.ps1 -WhatIf
```

* `Get-Status.ps1` pergunta ao serviço. Quando ele não responde, aparece o último status publicado; o campo `Source` diz `service` ou `registry` ([Status e relatórios](Status-e-Relatorios)).
* `Test-Configuration.ps1` também diz se a política reinicia o computador automaticamente e, se não, por quê ([CLI de diagnóstico](CLI-de-Diagnostico)).
* `Export-Diagnostics.ps1` está descrito em [Exportando diagnósticos](Exportando-Diagnosticos).
* `Reset-State.ps1` começa um ciclo novo: para o serviço, move o `state.json` e o backup para a pasta `Diagnostics` e inicia o serviço. O novo ciclo tem a carência de uma primeira instalação e o aviso mínimo; por isso, nunca causa uma reinicialização imediata. Só para suporte: descarta a contagem de adiamentos.

## Scripts para o Intune

| Script | Finalidade | Códigos de saída |
|---|---|---|
| `Detect-RebootManagerHealth.ps1` | O produto está instalado por completo, em execução e funcionando? | 0 saudável, 1 problema |
| `Remediate-RebootManagerHealth.ps1` | Executa o `Repair.ps1` que está no computador, também depois de uma instalação interrompida; nunca baixa nada | 0 reparado, 1 não reparado |
| `Detect-RebootCompliance.ps1` | O dispositivo está há mais tempo sem reiniciar do que a política permite? | 0 dentro do limite ou não conferido, 1 vencido |
| `Remediate-RebootCompliance.ps1` | Pede ao serviço que avalie agora, para que o usuário receba o lembrete atual; nunca reinicia | 0 pedido feito, 1 não foi possível |
| `Discovery-RebootCompliance.ps1` | Conformidade personalizada: uma linha de JSON para as regras de `RebootCompliance.json` | 0 |

Veja [Intune: Correções](Intune-Correcoes) e [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada).

## Logs

Os scripts de instalação e as ferramentas que mudam algo gravam logs em formato CMTrace na pasta do Intune Management Extension, quando ela existe, ou na pasta `Logs` do produto. Um log maior que 2 MB é renomeado na execução seguinte e três arquivos antigos são mantidos. Instalação e desinstalação usam `J365-RebootManager-Install.log`; reparo e reset, `J365-RebootManager-Repair.log`. A exportação não grava log ([Registros de log](Registros-de-Log)).

## Módulos

`RebootManager.Common.psm1` (caminhos, log, início em 64 bits, status, anonimização) e `RebootManager.Setup.psm1` (conferência do pacote, preparação, anotação do caminho de volta, serviço, permissões, retorno à versão anterior) são as peças dos scripts. Não foram feitos para uso direto e podem mudar em qualquer versão.

## Assinatura

Os scripts e programas da release oficial não têm assinatura de código. O Intune os executa com `-ExecutionPolicy Bypass`. Se os seus dispositivos só permitem código assinado (AppLocker, App Control for Business, política de execução AllSigned), gere o pacote e assine com o seu certificado: `Build-IntunePackage.ps1 -SigningCertificateThumbprint` assina programas, módulos e scripts e calcula os hashes depois ([Compilando o código](Compilando-o-Codigo)).

## Regras garantidas por testes

Testes estáticos falham quando um script tem erro de sintaxe, caractere fora de ASCII, falta de ajuda, sintaxe que exige PowerShell 7 ou um comando de uma lista proibida: comandos de reinicialização, downloads, `Invoke-Expression`, `Set-ExecutionPolicy`, mudanças no Defender ou no UAC, `AbortSystemShutdown`, `wuauserv`. O PSScriptAnalyzer passa por todos os scripts, e o instalador é testado em computadores Windows reais a cada compilação ([Testes e simulação](Testes-e-Simulacao)).
