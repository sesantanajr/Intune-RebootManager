# Intune: Conformidade personalizada

English: [Intune Custom Compliance](Intune-Custom-Compliance)

A **Conformidade personalizada** (Custom Compliance) do Intune permite que uma política de conformidade do Windows avalie um dispositivo com um script de descoberta e um arquivo de regras em JSON. O repositório inclui os dois arquivos para verificar se o Reboot Manager está instalado e em execução e se o dispositivo está dentro do uptime máximo. Esta página explica como os arquivos funcionam, como enviá-los e o que esperar. A avaliação é somente leitura e **nunca reinicia** o computador; marcar um dispositivo como não conforme não faz o Intune reiniciá-lo.

## Arquivos

| Arquivo | Origem | Função |
|---|---|---|
| `Discovery-RebootCompliance.ps1` | Pasta `Compliance` do `Intune-RebootManager-<versão>-Intune-files.zip` da [versão mais recente](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) (ou `scripts\Compliance` no repositório) | Script de descoberta: imprime **uma linha** de JSON comprimido. |
| `RebootCompliance.json` | Mesmo local | Arquivo de regras: três regras sobre os dados do script. |

## Requisitos e comportamento do Intune

* O script de descoberta roda como **SYSTEM** em um host de **32 bits por padrão**. Por isso o script lê o registro pela visão de 64 bits explicitamente e não depende de `HKLM:\SOFTWARE` sem `RegistryView`.
* A saída do script deve ser JSON em **uma linha** (`ConvertTo-Json -Compress`); os nomes dos campos precisam corresponder aos `SettingName` das regras.
* O arquivo de regras tem uma lista `Rules`, e cada regra tem `SettingName`, `Operator`, `DataType`, `Operand` e `RemediationStrings`. O idioma `en_US` em `RemediationStrings` é **obrigatório**.
* Operadores: `IsEquals`, `NotEquals`, `GreaterThan`, `GreaterEquals`, `LessThan`, `LessEquals`. Tipos de dados: `Boolean`, `Int64`, `Double`, `String`, `DateTime`, `Version`.
* O dispositivo precisa estar gerenciado pelo Intune. Os demais pré-requisitos da Microsoft para conformidade personalizada não são verificados pelo repositório; consulte "Custom compliance JSON files" e a documentação de conformidade, citadas em `docs/REFERENCES.md`.

## O que o script de descoberta retorna

```json
{"RebootManagerInstalled":true,"ServiceRunning":true,"PolicyValid":true,"WithinMaximumUptime":true,"UptimeHours":96.5,"ComplianceState":"Compliant","ManagementMode":"AuditOnly"}
```

(Os valores acima são um exemplo de formato, não uma saída real.)

| Campo | Tipo | Como é calculado |
|---|---|---|
| `RebootManagerInstalled` | Booleano | `RebootManager.Service.exe` existe em `Program Files\Jornada365\RebootManager`. |
| `ServiceRunning` | Booleano | O serviço `J365RebootManager` existe e está em execução. |
| `PolicyValid` | Booleano | `PolicyValid` do status publicado é 1. `false` se não há status. |
| `WithinMaximumUptime` | Booleano | Com status: `Compliance` diferente de `Overdue`. Sem status: o uptime do sistema operacional é menor ou igual a `MaximumUptimeHours` da política (168 quando não configurada). |
| `UptimeHours` | Número | Com status: `UptimeHours` publicado (uma casa decimal). Sem status: horas desde `LastBootUpTime` do sistema operacional. |
| `ComplianceState` | Texto | `Compliance` publicado (`Compliant`, `WarningPeriod`, `Overdue` ou `NotEvaluated`); `Error` se o script falhar. |
| `ManagementMode` | Texto | `Mode` publicado (modo efetivo); `Unknown` sem status. |

O status vem de `HKLM\SOFTWARE\Jornada365\RebootManager\Status`, que **só existe com `ComplianceReporting` habilitado** (padrão). Sem ele, a regra de uptime usa o uptime do sistema operacional, que o Fast Startup pode não zerar em um desligamento. Veja [Status e relatórios](Status-e-Relatorios) e [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup).

## O que o arquivo de regras exige

O arquivo avalia apenas os três primeiros campos; os demais ficam disponíveis para suas próprias regras:

| Regra (`SettingName`) | Operador e valor | Texto de correção (`en_US`) |
|---|---|---|
| `RebootManagerInstalled` | `IsEquals` `Boolean` `true` | "Reboot Manager is not installed." Entre em contato com o suporte de TI para instalar o app. |
| `ServiceRunning` | `IsEquals` `Boolean` `true` | "The Reboot Manager service is not running." Reiniciar o computador; se persistir, contatar o suporte. |
| `WithinMaximumUptime` | `IsEquals` `Boolean` `true` | "Your computer needs a restart." O computador está ligado por mais tempo do que a organização permite. |

Cada regra tem `MoreInfoUrl` apontando para a página da wiki em inglês `Intune-Custom-Compliance`. Os textos de `RemediationStrings` estão **somente em inglês (`en_US`)**. Para outros idiomas, acrescente blocos com o `Language` desejado ao arquivo; o idioma `en_US` deve permanecer.

## Configurar

O passo a passo com capturas de tela é o passo 4 do [Guia de implantação](Implantacao-no-Intune-Passo-a-Passo).

1. Em *Devices > Compliance > Scripts*, adicione `Discovery-RebootCompliance.ps1` para Windows 10 e posterior com **Run this script using the logged on credentials = No**, **Enforce script signature check = No** (a menos que você assine o script) e **Run script in 64 bit PowerShell Host = Yes**.
2. Crie uma **política de conformidade para Windows 10 e posterior**. Em *Compliance settings > Custom Compliance*, escolha **Require**, selecione o script e envie `RebootCompliance.json`.
3. Defina as ações para não conformidade e atribua a um grupo piloto. Comece sem ação de bloqueio e com período de carência longo.
4. Acompanhe o relatório da política e confira, no dispositivo, a saída do script com `Get-Status.ps1` (veja [Referência dos scripts](Referencia-dos-Scripts)).

> Se a política de conformidade for usada em Acesso Condicional, marcar um dispositivo como "vencido" pode bloquear o acesso do usuário. Alinhe os limites com `MaximumUptimeHours` e dê aos usuários tempo suficiente para reiniciar.

## Testar o script localmente

Em PowerShell 5.1 elevado, **em um dispositivo de teste**:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Discovery-RebootCompliance.ps1
```

A saída deve ser uma única linha de JSON. Use `ConvertFrom-Json` para conferir os tipos. O repositório também tem um teste de consistência entre os nomes dos campos do script e os `SettingName` do JSON (veja [Testes e simulação](Testes-e-Simulacao)); ele não substitui um teste real no Intune.

## Remediations ou Conformidade personalizada?

| Necessidade | Escolha |
|---|---|
| Relatar e agir (reavaliar, restaurar o serviço) | [Intune: Correções](Intune-Correcoes) |
| Alimentar a política de conformidade e o Acesso Condicional | Conformidade personalizada (esta página) |
| Apenas visibilidade | `Get-Status.ps1` e o registro `Status` |

## Veja também

* [Status e relatórios](Status-e-Relatorios)
* [Referência do registro](Referencia-do-Registro)
* [Modelo de segurança](Modelo-de-Seguranca)
