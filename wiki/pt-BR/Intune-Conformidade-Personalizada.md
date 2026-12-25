# Intune: Conformidade personalizada

English: [Intune Custom Compliance](Intune-Custom-Compliance)

Com a conformidade personalizada, uma política de conformidade do Intune pode conferir o que um script lê no dispositivo. Os dois arquivos deste produto informam se o Reboot Manager está instalado e em execução, e se o computador foi reiniciado dentro do limite. Eles só informam: marcar um dispositivo como não conforme nunca o reinicia.

**Com capturas de tela:** passo 4 do [guia de implantação](Implantacao-no-Intune-Passo-a-Passo).

## Arquivos

Os dois estão na pasta `Compliance` do [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip).

| Arquivo | Uso |
|---|---|
| `Discovery-RebootCompliance.ps1` | O script. Somente leitura; escreve uma linha de JSON |
| `RebootCompliance.json` | As regras que o Intune compara com essa linha |

## O que é conferido

| Regra | O dispositivo está conforme quando | Texto para o usuário |
|---|---|---|
| `RebootManagerInstalled` | o programa do serviço está instalado | *Reboot Manager is not installed.* |
| `ServiceRunning` | o serviço está em execução | *The Reboot Manager service is not running.* |
| `WithinMaximumUptime` | o dispositivo não está vencido | *Your computer needs a restart.* |

Um dispositivo no período de aviso continua conforme. O script também evita alarmes falsos:

* Um computador ligado há menos de 15 minutos não é relatado como *serviço parado*, porque o Windows inicia o serviço com atraso. Um serviço desabilitado é relatado.
* Enquanto o produto está sendo instalado ou atualizado, ele conta como instalado e em execução.
* O tempo vem do próprio serviço. Se ele não responde, o tempo é estimado a partir da última avaliação ou da última partida do Windows.

## Configurar

Os nomes são os do portal em inglês.

1. **Script:** *Devices > Compliance > Scripts > Add > Windows 10 and later*. Envie o `Discovery-RebootCompliance.ps1`. *Run this script using the logged on credentials* = **No**, *Enforce script signature check* = No (a menos que você o assine), *Run script in 64 bit PowerShell Host* = Yes ou No, os dois funcionam.
2. **Política:** *Devices > Compliance > Policies > Create policy*, plataforma *Windows 10 and later*. Em *Compliance settings > Custom Compliance*, escolha **Require**, selecione o script e envie o `RebootCompliance.json`.
3. **Ações para não conformidade:** dê alguns dias de carência, principalmente se o Acesso Condicional usa a conformidade. Senão, um dispositivo vencido perderia o acesso na hora.
4. **Atribuição:** primeiro um grupo piloto de dispositivos.

A Microsoft descreve o recurso em [Use custom compliance settings](https://learn.microsoft.com/intune/device-security/compliance/custom-settings).

## A saída do script

```json
{"RebootManagerInstalled":true,"ServiceRunning":true,"PolicyValid":true,"WithinMaximumUptime":true,"UptimeHours":42.3,"ComplianceState":"Compliant","ManagementMode":"NotifyOnly"}
```

| Campo | Tipo | Significado |
|---|---|---|
| `RebootManagerInstalled` | Boolean | `RebootManager.Service.exe` está instalado |
| `ServiceRunning` | Boolean | O serviço está em execução, com as exceções acima |
| `PolicyValid` | Boolean | A política não tem valor errado. `false` quando o serviço não responde |
| `WithinMaximumUptime` | Boolean | `false` só quando `ComplianceState` é `Overdue` |
| `UptimeHours` | Double | Horas desde a última reinicialização que conta |
| `ComplianceState` | String | `Compliant`, `WarningPeriod`, `Overdue`; `Error` quando o script falhou |
| `ManagementMode` | String | O modo efetivo, por exemplo `AuditOnly`, `NotifyOnly` ou `MandatoryRestart`; `Unknown` quando o serviço não responde |

Você pode acrescentar regras para os outros campos, por exemplo `PolicyValid`, na sua cópia do arquivo JSON. O Intune exige os textos em `en_US`; outros idiomas podem ser acrescentados em `RemediationStrings`.

Para experimentar o script em um dispositivo, como administrador:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Discovery-RebootCompliance.ps1
```

## Bom saber

* Um dispositivo sem o Reboot Manager fica não conforme por causa da primeira regra.
* Um administrador local pode alterar o serviço e o registro. O resultado é tão confiável quanto o dispositivo ([Limitações conhecidas](Limitacoes-Conhecidas)).
* Com os arquivos da 1.0.0, o Intune aceitou o script e as regras, e a política foi criada. A avaliação de um dispositivo real pelo Intune ainda não foi testada ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

Veja também: [Intune: Correções](Intune-Correcoes), [Status e relatórios](Status-e-Relatorios).
