# Referência do registro

English: [Registry Reference](Registry-Reference)

Todas as chaves de registro que o produto lê ou grava. As chaves de `HKLM` ficam na visão de 64 bits: leia-as a partir de um processo de 64 bits.

| Chave | Quem grava | Finalidade |
|---|---|---|
| `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` | Intune ou Política de Grupo | A política. O produto só lê |
| `HKLM\SOFTWARE\Jornada365\RebootManager` | Instalador, serviço | O produto instalado |
| `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | Serviço | A situação atual, para scripts e relatórios |
| `HKLM\SOFTWARE\Jornada365\RebootManager\KernelSession` | Serviço | Reconhece uma partida de verdade do Windows |
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Jornada365.RebootManager` | Instalador | A entrada em *Configurações > Aplicativos* |
| `HKLM\SYSTEM\CurrentControlSet\Services\J365RebootManager` | Instalador, por meio do Windows | O serviço |
| `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` | Agente, para cada usuário | Nome e ícone das notificações |

## Política

`HKLM\SOFTWARE\Policies\Jornada365\RebootManager`

* A [referência de políticas](Referencia-de-Politicas) lista os 115 valores com tipo, padrão e faixa.
* Um valor ausente significa *não configurado*: vale o padrão. Chave vazia ou ausente significa que o produto só observa.
* Uma política alterada passa a valer assim que fica dez segundos sem mudar; por isso, uma gravada só pela metade nunca conta. Se o Windows não avisar da alteração, o serviço a encontra na próxima avaliação (15 minutos por padrão).
* Números são esperados como `REG_DWORD`. `REG_QWORD` e um número inteiro em texto também são aceitos. Variáveis de ambiente em textos não são expandidas.
* Um valor de tipo errado ou fora da faixa torna a política inválida. Os lembretes continuam com a última política válida, e o produto nunca reinicia o computador por conta própria até o valor ser corrigido. Valores desconhecidos são ignorados, com um aviso no log.

O que vale em um computador: `RebootManager.Diagnostics.exe effective-policy` ([CLI de diagnóstico](CLI-de-Diagnostico)).

## Produto

`HKLM\SOFTWARE\Jornada365\RebootManager`

| Valor | Tipo | Conteúdo |
|---|---|---|
| `Version` | REG_SZ | Versão instalada, por exemplo `2.0.0`. Gravada por último, quando todo o resto está no lugar; o [script de detecção](Intune-App-Win32) a lê |
| `InstallPath` | REG_SZ | `C:\Program Files\Jornada365\RebootManager` |
| `InstalledUtc` | REG_SZ | Momento da instalação ou atualização (UTC, ISO 8601) |
| `ShortcutPath` | REG_SZ | Atalho no menu Iniciar que o Windows exige para as notificações |

A subchave `KernelSession` é volátil: o Windows a descarta quando realmente desliga ou reinicia, e a mantém na suspensão, na hibernação e na Inicialização Rápida. É assim que o serviço reconhece uma nova partida sem depender do relógio ([Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)).

## Status

`HKLM\SOFTWARE\Jornada365\RebootManager\Status`

O serviço grava estes valores a cada avaliação. Com `ComplianceReporting` = 0, ele remove a chave. O significado dos valores está em [Status e relatórios](Status-e-Relatorios).

| Valor | Tipo | Conteúdo |
|---|---|---|
| `State` | REG_SZ | `Disabled`, `AuditOnly`, `Monitoring`, `Warning`, `Snoozed`, `DeferredByException`, `FinalWarning`, `RestartPending`, `RestartInitiated` ou `PolicyError` |
| `Mode` | REG_SZ | `Disabled`, `AuditOnly`, `NotifyOnly`, `GracefulRestart`, `MandatoryRestart` ou `ForceRestartAfterCountdown` |
| `Stage` | REG_SZ | `None`, `Normal`, `Warning`, `Critical` ou `FinalCountdown` |
| `Compliance` | REG_SZ | `Compliant`, `WarningPeriod` ou `Overdue` |
| `UptimeHours` | REG_SZ | Horas desde a última reinicialização que conta, por exemplo `42.35` |
| `LastValidBootUtc` | REG_SZ | Momento dessa reinicialização |
| `LastValidBootKind` | REG_SZ | Como essa partida foi classificada, por exemplo `ColdBootAfterRestart` |
| `DeadlineUtc` | REG_SZ | O prazo final. O computador só reinicia nesse momento nos modos com reinicialização automática |
| `SnoozesUsed` | REG_DWORD | Adiamentos usados |
| `SnoozesRemaining` | REG_SZ | Adiamentos restantes, ou `unlimited` |
| `PendingUpdateRestart` | REG_DWORD | 1 quando o Windows aguarda uma reinicialização |
| `PolicyValid` | REG_DWORD | 1 quando a política é válida |
| `PolicyHash` | REG_SZ | Impressão digital da política, para comparar computadores |
| `CycleId` | REG_SZ | Identificador do ciclo atual |
| `LastEvaluationUtc` | REG_SZ | Momento da última avaliação |
| `Version` | REG_SZ | Versão do serviço em execução |

Os horários são UTC em formato ISO 8601, e os números em texto usam ponto, em qualquer idioma do Windows.

```powershell
Get-ItemProperty 'HKLM:\SOFTWARE\Jornada365\RebootManager\Status' |
    Select-Object State, Mode, Stage, Compliance, UptimeHours, DeadlineUtc, SnoozesRemaining, PolicyValid
```

A chave mostra a última avaliação. Para a resposta ao vivo do serviço, use o `Get-Status.ps1` ou `RebootManager.Diagnostics.exe status`.

## Lista de aplicativos

`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Jornada365.RebootManager`

Os valores de costume: `DisplayName` (*Jornada 365 Reboot Manager*), `DisplayVersion`, `Publisher`, `DisplayIcon`, `InstallLocation`, `InstallDate`, `EstimatedSize`, `UninstallString`, `QuietUninstallString`, `URLInfoAbout`, `HelpLink`. Ferramentas de inventário, inclusive a do Intune, leem esses valores.

## Notificações de um usuário

`HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager`

| Valor | Tipo | Conteúdo |
|---|---|---|
| `DisplayName` | REG_SZ | Nome do remetente, vindo de `ApplicationDisplayName` |
| `IconUri` | REG_SZ | Caminho do ícone, se houver um configurado |

## O que o produto só lê

| Local | Por quê |
|---|---|
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired` | Reinicialização pendente do Windows Update ([Integração com o Windows Update](Integracao-com-Windows-Update)) |
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending` | Reinicialização pendente de componentes do Windows |
| `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager`, `PendingFileRenameOperations` | Indício de arquivos que esperam uma reinicialização. Só vai para o log do serviço |
| `HKCU\…\CapabilityAccessManager\ConsentStore\microphone` | Microfone em uso, sinal de reunião ([Exceções e adiamentos automáticos](Excecoes)) |
| `HKCU\…\Themes\Personalize` | Tema claro ou escuro do usuário |

## Depois da remoção

O `Uninstall.ps1` remove a chave do produto com as subchaves, a entrada na lista de aplicativos, o serviço e as entradas de notificação dos usuários conectados. Ele nunca toca na política: ela pertence ao Intune e à Política de Grupo ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)).
