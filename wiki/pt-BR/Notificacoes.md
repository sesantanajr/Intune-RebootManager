# Notificações

English: [Notifications](Notifications)

O agente do usuário avisa sobre a reinicialização por três canais: notificação toast do Windows, janela de lembrete e ícone na área de notificação. Esta página descreve cada canal, como o modo de notificação os combina, o que é exibido em cada estágio e quais limitações o Windows impõe. Fechar a janela **nunca** concede adiamento.

## Pré-visualização

As imagens são geradas pelo próprio aplicativo (`RebootManager.Diagnostics.exe preview --stage <estágio> --screenshot <arquivo>`, veja [CLI de diagnóstico](CLI-de-Diagnostico)). O modo de pré-visualização não reinicia nada.

| Normal | Warning |
|---|---|
| ![Estágio Normal, tema claro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Normal-light.png) | ![Estágio Warning, tema claro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Warning-light.png) |
| **Critical** | **Contagem final** |
| ![Estágio Critical, tema claro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Critical-light.png) | ![Contagem final, tema claro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-FinalCountdown-light.png) |
| **Reinicialização agendada** | |
| ![Reinicialização agendada, tema claro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Scheduled-light.png) | |

*Modo de pré-visualização com dados de exemplo.*

Variantes em tema escuro: `pt-BR-Normal-dark.png`, `pt-BR-Warning-dark.png`, `pt-BR-Critical-dark.png`, `pt-BR-FinalCountdown-dark.png` e `pt-BR-Scheduled-dark.png`, na mesma pasta.

## Canais

| Canal | Descrição |
|---|---|
| Toast | Notificação do Windows enviada pelo agente, com título, mensagem, logotipo, barra de progresso do uptime e botões *Abrir* e, quando há adiamento disponível e não é a contagem final, *Lembrar mais tarde* (ou "Adiar {duração}"). Expira em 12 horas (1 hora na contagem final). |
| Janela de lembrete | Janela WPF acessível com cabeçalho corporativo, uptime, prazo, adiamentos restantes, barra de progresso e botões. Nunca é modal para a área de trabalho e nunca bloqueia a entrada em outras janelas. |
| Ícone na área de notificação | Menu com "Abrir lembrete de reinicialização" e "Reiniciar agora..."; dica "{nome}: reinicialização necessária". Clique com o botão esquerdo abre o lembrete. |

A janela mostra os botões conforme o estado: *Reiniciar agora*, *Lembrar mais tarde* / *Adiar {duração}*, *Agendar*, *Cancelar agendamento* (enquanto há um agendamento) e *Obter ajuda* (link de suporte). O botão de suporte só aparece quando `SupportUrl` é https ou há e-mail de suporte. O telefone e o e-mail de suporte também aparecem como texto.

* Um lembrete vem para a frente, mas não toma o teclado: ninguém aperta um botão sem querer enquanto digita. Só uma janela que o próprio usuário abre recebe o teclado.
* A janela fica dentro da área visível, também com texto grande ou quando a tela muda.
* Quando um pedido não é aceito, a janela explica o motivo no idioma do usuário, por exemplo "Não há mais adiamentos disponíveis." Se o Windows não reiniciou depois de um pedido, a janela também diz isso e volta a oferecer as opções.
* Um toast desaparece quando fica desatualizado: alguém respondeu na janela, a contagem começou ou a reinicialização aconteceu. Os botões dele nunca agem sobre um estado antigo.

## Modo de notificação

`NotificationMode` (padrão `3`, ToastWithDialogFallback) seleciona os canais usados nos lembretes:

| Valor | Nome | Comportamento |
|---|---|---|
| 0 | `ToastOnly` | Somente toast. A janela só aparece como contingência (ver abaixo) e na contagem final. |
| 1 | `DialogOnly` | Somente janela. |
| 2 | `ToastAndDialog` | Toast e janela juntos. |
| 3 | `ToastWithDialogFallback` | Toast; a janela substitui o toast quando ele falha ou está desativado (conforme `ToastFallback`). |

Duas políticas ligam ou desligam canais: `ToastEnabled` e `DialogEnabled` (ambas habilitadas por padrão). A **contagem final sempre abre a janela**, mesmo com `DialogEnabled` desabilitada (a reinicialização está a minutos), pois um toast pode ser silenciado por Não Incomodar, Foco ou configurações do usuário.

`PreventDuplicateNotifications` (padrão habilitado) faz o toast substituir o anterior (mesma etiqueta) e evita abrir a janela quando o toast já foi exibido, exceto no modo `ToastAndDialog`.

### Contingência do toast

`ToastFallback` (padrão `2`) decide quando a janela substitui o toast, nos modos `ToastOnly` e `ToastWithDialogFallback`:

| Valor | Nome | Quando a janela aparece |
|---|---|---|
| 0 | `None` | Nunca (só o toast). |
| 1 | `OnFailure` | O toast não pôde ser exibido. |
| 2 | `OnFailureOrDisabled` | Também quando o usuário ou uma política desativou as notificações do aplicativo (`ToastNotifier.Setting`). |

Se nenhum canal está disponível, o lembrete fica apenas no ícone da área de notificação e o evento 1202 é registrado.

## Estágios e textos padrão

| Estágio | Título | Mensagem |
|---|---|---|
| Normal | Reinicialização recomendada | O computador está ligado há {UptimeDays} dias sem reiniciar. Reinicie quando for conveniente para concluir atualizações e manter o bom funcionamento. |
| Warning | Reinicie o computador | O computador precisa ser reiniciado. Salve seu trabalho e reinicie antes de {Deadline}. |
| Critical (reinicialização automática) | Reinicialização obrigatória | O computador será reiniciado automaticamente em {Deadline}. Salve seu trabalho e reinicie agora para escolher o momento. |
| Critical (somente notificar) | Reinicialização obrigatória | O computador está com a reinicialização atrasada. Salve seu trabalho e reinicie assim que possível. |
| FinalCountdown | O computador será reiniciado em breve | O computador será reiniciado em {Countdown}. Salve seu trabalho e feche os aplicativos agora. |

As mensagens são substituídas pelas políticas `InitialMessage`, `WarningMessage`, `CriticalMessage` e `FinalCountdownMessage`; o título, por `NotificationTitle`; o rodapé, por `FooterMessage`. Veja [Variáveis de mensagem](Variaveis-de-Mensagem). O idioma dos textos internos vem de `Language` (`0` Auto, `1` EnUs, `2` PtBr); mensagens personalizadas são exibidas exatamente como configuradas.

## Aparência e comportamento

| Política | Padrão | Efeito |
|---|---|---|
| `DialogPosition` | `0` Center | Posição da janela no monitor onde está o ponteiro do mouse: `0` Center, `1` BottomRight, `2` TopRight. |
| `NotificationSound` | `0` Default | `0` Default (som de notificação padrão do Windows), `1` Silent (toast sem som), `2` Alarm (som de lembrete do Windows; na contagem final, o som de alarme se repete até a pessoa reagir). A janela toca um som do sistema, exceto em Silent. |
| `NotificationPriority` | `1` High | `0` Normal usa um toast padrão. `1` High usa o cenário *reminder* do toast, que permanece na tela até a ação do usuário, e prioridade alta. `2` Urgent usa o cenário *urgent* no Windows 11 versão 22H2 ou posterior, que pode aparecer mesmo com Não Incomodar ativo; o Windows deixa o usuário permitir ou recusar isso para cada aplicativo. Versões anteriores recebem *reminder*. O estágio Critical sempre usa prioridade alta e a contagem final sempre permanece na tela. |
| `WindowCloseBehavior` | `0` CloseAndRemind | `0` fecha e lembra de novo após `NotificationRepeatMinutes`. `1` MinimizeToTray oculta no ícone. O fechamento é registrado e nunca consome nem concede adiamento. |
| `FinalCountdownVisibility` | `1` AllowMinimize | Só vale na contagem final. `0` AlwaysVisible mantém a contagem em primeiro plano, sem minimizar, e ignora o fechamento. `1` AllowMinimize transforma o fechamento em minimizar e a janela pode permanecer minimizada. `2` AllowCloseAndReopen permite fechar; com `UiAutoRestore` habilitada, o agente reabre a janela em cerca de um minuto. A entrada global nunca é bloqueada. |
| `ConfirmRestartNow` | Habilitado | Pede confirmação antes de *Reiniciar agora*. Quando outras pessoas estão conectadas, a pergunta é sempre feita. |
| `UiAutoRestore` | Habilitado | Na contagem final, o agente verifica a cada minuto e reabre ou restaura a janela fechada ou minimizada (exceto minimizada com `AllowMinimize`). |
| `ShowCompanyName`, `ShowUptime`, `ShowDeadline`, `ShowRemainingSnoozes`, `ShowSupportLink`, `ShowProgressBar` | Habilitados | Escolhem os blocos de informação da janela. |

## Lembretes retidos

O agente **retém a exibição** de um lembrete novo enquanto uma apresentação, um aplicativo em tela cheia ou uma reunião estiver ativo (conforme `DeferDuringPresentation`, `DeferDuringFullScreen` e `DeferDuringMeetings`), nos estágios abaixo de Critical. Lembretes críticos e a contagem final não são retidos. Veja [Exceções e adiamentos automáticos](Excecoes).

Quando a janela fica aberta sem interação por `IgnoredNotificationTimeoutMinutes` (padrão 10), a notificação é considerada ignorada (evento 1204). Veja [Estratégias de adiamento](Estrategias-de-Adiamento).

## AppUserModelID e identidade do toast

Aplicativos de área de trabalho não empacotados precisam de um AppUserModelID para enviar toast. O produto usa `Jornada365.RebootManager`:

* O serviço cria um atalho no menu Iniciar de todos os usuários (`<nome de exibição>.lnk`, nome derivado de `ApplicationDisplayName`) e guarda o caminho em `HKLM\SOFTWARE\Jornada365\RebootManager\ShortcutPath`.
* O agente registra o nome e o ícone em `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` (`DisplayName` e `IconUri`).
* Imagens de toast precisam ser arquivos locais; o produto usa as cópias validadas do cache.

Se o atalho e o registro falharem, o toast falha e a janela de contingência é usada. Processos elevados não conseguem exibir toasts, e o agente nunca é elevado. Veja [Referência do registro](Referencia-do-Registro).

## Se o agente não puder rodar

Um software de segurança pode bloquear o agente, ou alguém pode encerrá-lo. Quando ele fica um minuto em silêncio durante a contagem final, o próprio Windows mostra na sessão uma mensagem simples com um botão OK: o nome de exibição do produto e a hora da reinicialização. Isso acontece uma vez por contagem, e o evento 2101 registra. Os outros lembretes dependem do agente.

## Limitações do Windows

* **Assistente de foco e Não Incomodar não são detectáveis** por aplicativos de área de trabalho. O Windows reporta o toast como entregue e o envia, em silêncio, à central de notificações. Por isso, no modo padrão, a janela não aparece nesse caso. A contagem final não é afetada, porque usa sempre a janela.
* A detecção de reunião é heurística. Veja [Limitações conhecidas](Limitacoes-Conhecidas).
* O som `Alarm` usa o som de lembrete do Windows no toast; a janela toca um som do sistema.

## Veja também

* [Identidade visual](Identidade-Visual)
* [Acessibilidade](Acessibilidade)
* [IDs de evento](IDs-de-Evento) (1201 a 1204)
