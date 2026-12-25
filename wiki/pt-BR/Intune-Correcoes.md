# Intune: Correções (Remediations)

English: [Intune Remediations](Intune-Remediations)

Dois pares opcionais de scripts para as *Correções* (Remediations) do Intune: um mantém o produto funcionando, o outro lembra os usuários de dispositivos vencidos. **Nenhum deles reinicia um computador, nunca.** O produto funciona sem eles.

> Os scripts são testados em computadores Windows reais a cada compilação, em PowerShell de 32 e de 64 bits. Eles ainda não foram executados pelo próprio Intune: o tenant usado na documentação não tem a verificação de licença do Windows, e sem ela o Intune não oferece as Correções ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

## Requisitos

* A Microsoft exige Windows Enterprise E3/E5, Education A3/A5 ou Windows VDA para as Correções, e a verificação de licença precisa estar habilitada no tenant ([Microsoft: Remediations](https://learn.microsoft.com/intune/device-management/tools/deploy-remediations)).
* Os scripts estão na pasta `Remediations` do [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip).

## Par 1: saúde do produto

O `Detect-RebootManagerHealth.ps1` pergunta ao próprio serviço se ele funciona, em vez de só olhar se está iniciado.

| Saída | Significado |
|---|---|
| `Reboot Manager is healthy. 2.0.0` | Tudo funciona |
| `A setup of Reboot Manager is running; checked again next time.` | Não é um problema |
| `Reboot Manager has a problem: the last setup was interrupted` | Por exemplo, por falta de energia. A correção traz a versão anterior de volta; depois o Intune instala a nova outra vez |
| `Reboot Manager has a problem: missing RebootManager.UI.exe` | Falta um arquivo de programa |
| `… service not installed`, `… service disabled`, `… service Stopped` | O serviço não está em execução. Um computador ligado há menos de 15 minutos não é relatado, porque o Windows inicia o serviço com atraso |
| `… the service runs but does not answer` | Ele não respondeu duas vezes em um minuto |
| `… no evaluation for 6 hours` | O serviço responde, mas não avalia há mais de 5 horas |
| `… policy invalid …` | Um valor da política está errado. Nenhum script conserta isso: corrija o perfil |

O `Remediate-RebootManagerHealth.ps1` executa o `Repair.ps1` instalado: desfaz uma instalação interrompida, confere os arquivos, restaura as permissões, o serviço e suas ações de recuperação, e inicia o serviço, ou o reinicia quando ele não responde. Não baixa nada. Quando há arquivos ausentes ou danificados, a saída diz que o app Win32 precisa ser implantado de novo.

## Par 2: tempo sem reiniciar

O `Detect-RebootCompliance.ps1` escreve uma linha e só relata um problema quando o dispositivo está vencido:

```text
Compliance=Overdue; UptimeHours=171.4; Stage=Critical; Mode=NotifyOnly; Deadline=2026-12-20T09:00:00Z; Snoozes=5/0; PendingUpdateRestart=True
```

| Compliance | Significado | Problema |
|---|---|---|
| `Compliant` | Abaixo do limite de aviso | Não |
| `WarningPeriod` | Os lembretes começaram | Não |
| `Overdue` | Acima do tempo máximo | **Sim** |

Quando o serviço não responde, o tempo é estimado a partir da última avaliação ou da última partida do Windows, e a linha diz isso. Um erro do próprio script não é relatado como problema.

O `Remediate-RebootCompliance.ps1` pede ao serviço que avalie agora, para que o usuário receba o lembrete atual. Se e quando o computador reinicia continua sendo decisão da política.

Mesmo sem o segundo script este par é útil: a coluna de saída no Intune é um relatório de toda a frota.

## Criar no Intune

*Devices > Scripts and remediations > Remediations > Create*, uma vez para cada par.

| Configuração | Valor |
|---|---|
| Run this script using the logged-on credentials | **No** (SYSTEM) |
| Enforce script signature check | No, a menos que você assine os scripts |
| Run script in 64-bit PowerShell | Yes ou No, os dois funcionam |
| Atribuição | O grupo de dispositivos do app |
| Agendamento | Uma vez por dia basta |

Comece pelo par de saúde. Use o segundo quando os dispositivos estiverem pelo menos na fase *lembrar*: enquanto o produto só observa, os usuários não veem lembretes.

Para experimentar um script em um dispositivo, como administrador:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Detect-RebootManagerHealth.ps1; $LASTEXITCODE
```

## Correções ou conformidade personalizada?

| Você quer | Use |
|---|---|
| Encontrar e reparar problemas, ver um relatório | Correções (esta página) |
| Marcar um dispositivo como não conforme, por exemplo para o Acesso Condicional | [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada) |

Veja também: [Status e relatórios](Status-e-Relatorios), [Referência dos scripts](Referencia-dos-Scripts), [Solução de problemas](Solucao-de-Problemas).
