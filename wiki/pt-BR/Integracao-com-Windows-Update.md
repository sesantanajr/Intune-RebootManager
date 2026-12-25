# Integração com o Windows Update

English: [Windows Update Integration](Windows-Update-Integration)

O Reboot Manager convive com o Windows Update, o Intune e o Configuration Manager: ele detecta quando o Windows aguarda uma reinicialização, pode antecipar o ciclo por causa disso e pede ao Windows que instale atualizações pendentes durante a reinicialização que ele mesmo solicita. Ele **nunca** cancela reinicializações dessas origens, não desativa o Windows Update e não altera o horário ativo do Windows Update.

## O que é detectado

| Sinal | Origem | Confiabilidade |
|---|---|---|
| `WindowsUpdateAgent` | `Microsoft.Update.SystemInfo.RebootRequired` (API do Windows Update Agent) | Sinal oficial da Microsoft |
| `WindowsUpdateRebootRequiredKey` | Chave `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired` | Convenção, não contrato de API |
| `ComponentBasedServicing` | Chave `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending` | Convenção, não contrato de API |
| `PendingFileRenameOperations` | Valor em `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager` | Só um indício: vai para o log do serviço, nunca dispara nada |

Qualquer um dos três primeiros sinais marca a reinicialização como pendente. A Microsoft documenta oficialmente apenas a API do Windows Update Agent; o significado das chaves de registro é uma convenção usada pela comunidade e pode mudar. O resultado é guardado em cache por 5 minutos. A chave de status mostra o resultado (`PendingUpdateRestart`), e uma linha no log do serviço diz quais são os sinais sempre que eles mudam ([Status e relatórios](Status-e-Relatorios), [Registros de log](Registros-de-Log)).

## Políticas

| Política | Valor | Padrão | Efeito |
|---|---|---|---|
| Detectar Reinicialização Pendente do Windows Update | `DetectPendingRestart` | Habilitado (1) | Detecta o estado pendente, mostra-o nas mensagens e o usa em `PendingRestartNotification`. Desabilitado: atualizações pendentes são ignoradas. |
| Coordenar com Solicitações de Reinicialização Existentes | `CoordinateRestartRequests` | Habilitado (1) | Nunca solicita reinicialização enquanto o Windows já está desligando e usa `SHUTDOWN_INSTALL_UPDATES` quando há atualização pendente. Desabilitado: a reinicialização é solicitada sem esse sinalizador (as demais proteções sempre se aplicam). |
| Configurar a Notificação de Reinicialização Pendente | `PendingRestartNotification` | `0` = KeepUptimeCycle | `0`: a pendência só é mencionada nas mensagens. `1` (AdvanceCycle): a fase de aviso começa imediatamente e o prazo passa a ser o menor entre o prazo de uptime e `PendingRestartDeadlineHours`. |
| Configurar o Prazo da Reinicialização Pendente | `PendingRestartDeadlineHours` | 72 (faixa 1 a 720) | Horas após a primeira detecção até o prazo, quando `AdvanceCycle` está selecionado. O aviso mínimo e as carências continuam valendo. |
| Evitar Notificações de Reinicialização Duplicadas | `PreventDuplicateNotifications` | Habilitado (1) | Mantém um canal por vez: uma notificação nova substitui a anterior, e a janela não aparece junto com a notificação, exceto no modo `ToastAndDialog`. As notificações próprias do Windows Update são controladas pelo Windows e **não** são suprimidas. |

### Efeito de `AdvanceCycle`

Com `PendingRestartNotification = 1`, no momento em que a pendência é detectada (tempo de ciclo *P*):

* o limite de aviso passa a ser o menor entre `WarningThresholdHours` e *P*;
* o prazo passa a ser o menor entre `MaximumUptimeHours` e *P* mais `PendingRestartDeadlineHours`.

Os pisos de proteção continuam valendo: aviso mínimo, carência da primeira instalação e carências pós-logon e pós-retorno. Veja [Prazos e contagem final](Prazos-e-Contagem-Final). Se a pendência desaparece, o ajuste é desfeito.

## Instalação de atualizações na reinicialização

Quando o Reboot Manager solicita a reinicialização com `CoordinateRestartRequests` e `DetectPendingRestart` habilitadas e há pendência, o pedido inclui `SHUTDOWN_INSTALL_UPDATES`. O evento 1600 registra `install updates: True` e o log do serviço registra "install updates" no envio. Se o Windows rejeitar as opções (`ERROR_INVALID_PARAMETER`), o serviço repete a chamada sem elas; se `InitiateShutdownW` não aceitar o pedido de forma alguma, a função usada no lugar não tem opções. A reinicialização acontece mesmo assim e o Windows Update instala as atualizações do seu jeito. Como o Windows decide quais atualizações são aplicadas nessa reinicialização não é detalhado além da documentação da API `InitiateShutdownW`.

## Mensagens

Quando há reinicialização pendente do Windows Update, a janela de lembrete mostra a nota "Atualizações do Windows aguardam esta reinicialização." Em reinicialização automática em espera, também aparece "Reinicialização automática em espera: {motivo}". Veja [Notificações](Notificacoes).

## Quando outra ferramenta reinicia antes

O Windows Update, o Intune ou o Configuration Manager podem reiniciar o dispositivo **antes** do prazo do Reboot Manager. Isso não é cancelado nem impedido: a reinicialização conta como boot válido e abre um novo ciclo (evento 1010). Se uma ferramenta já iniciou o desligamento quando a contagem termina, o Reboot Manager não envia outro pedido (evento 1604).

## Recomendações

* Mantenha `DetectPendingRestart` e `CoordinateRestartRequests` habilitadas.
* Use `AdvanceCycle` quando a política da organização exige reiniciar em poucos dias após uma atualização, e ajuste `PendingRestartDeadlineHours` ao SLA de atualização.
* Coordene o horário de reinicialização do Windows Update, do Intune e do Reboot Manager para que os usuários não vejam avisos conflitantes: o Reboot Manager não controla as notificações do Windows Update.

## Veja também

* [Modos de reinicialização](Modos-de-Reinicializacao)
* [Referência de políticas](Referencia-de-Politicas)
* [Limitações conhecidas](Limitacoes-Conhecidas)
