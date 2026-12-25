# Acessibilidade

English: [Accessibility](Accessibility)

A janela de lembrete foi projetada para uso apenas com teclado, leitores de tela, alto contraste, temas claro e escuro, escala de DPI por monitor e vários monitores. Esta página lista o que o código implementa. Ela **não** é uma declaração de conformidade e não substitui um teste com os leitores de tela e os dispositivos da sua organização: nenhum teste com pessoas que usam tecnologias assistivas foi feito.

## Teclado

| Recurso | Comportamento |
|---|---|
| Navegação | Todos os botões são controles padrão do WPF, alcançáveis com Tab e Shift+Tab e acionáveis com Enter ou Espaço. |
| Esc | Fecha o painel de escolha (confirmação, adiamento, agendamento) se ele estiver aberto; caso contrário, fecha a janela. Na contagem final, o fechamento obedece a `FinalCountdownVisibility` (veja abaixo). |
| Foco em escolhas | Quando um painel de escolha abre (por exemplo "Reiniciar agora?" ou "Adiar por"), o foco vai para o primeiro botão do painel. |
| Foco da janela | O agente **não rouba o foco** de quem está digitando em outro aplicativo: a janela vem para o primeiro plano sem ativação, a menos que o usuário a tenha aberto. |
| Sem modal | A janela nunca é modal para a área de trabalho e nunca bloqueia a entrada em outras janelas. |

## Leitores de tela (UI Automation)

* O título da janela é exposto como cabeçalho de nível 1.
* O texto da contagem regressiva e o texto de resultado das ações ("Lembrete adiado.", "Reinicialização agendada.") são regiões vivas de leitura educada (`LiveSetting = Polite`).
* A contagem regressiva é anunciada **uma vez por minuto**, em minutos inteiros, e não a cada segundo, para não interromper o usuário.
* A barra de progresso recebe o nome "Tempo desde a última reinicialização: N%".
* O botão *Reiniciar agora* tem texto de ajuda com o aviso sobre trabalho não salvo e, se for o caso, sobre outras pessoas conectadas.
* Botões e textos que não se aplicam no momento não são anunciados (Windows 10 versão 1903 e posteriores).
* A janela tem identificador de automação (`ReminderWindow`), útil em testes de UI.

## Alto contraste

Com o alto contraste do Windows ativo, o aplicativo ignora cores e temas da política e usa as cores do sistema: fundo, texto, destaque, foco e contornos vêm de `SystemColors`. O alto contraste **sempre prevalece** sobre `PrimaryColor`, `SecondaryColor`, `WarningColor`, `CriticalColor` e `ThemeMode`. A janela reage à mudança de preferências do usuário (cor, acessibilidade e estilo visual) enquanto está aberta.

## Temas claro e escuro

`ThemeMode` aceita `0` System (segue o modo de aplicativos do Windows do usuário), `1` Light e `2` Dark. A cor do texto sobre a cor de destaque é escolhida pelo contraste (branco quando a razão é pelo menos 4,5; senão, preto). Uma cor corporativa muito escura sobre fundo escuro é clareada para manter a leitura.

## Cor não é o único sinal

Segundo a descrição da política *Configurar as Cores de Status*, os estágios Warning e Critical também são identificados por texto: o título muda a cada estágio ("Reinicialização recomendada", "Reinicie o computador", "Reinicialização obrigatória" e "O computador será reiniciado em breve"). Mantenha títulos e mensagens que descrevam o estágio mesmo quando personalizar o texto.

## DPI e vários monitores

* O aplicativo declara `PerMonitorV2` (com `PerMonitor` como alternativa), então o texto e as imagens permanecem nítidos ao mover a janela entre monitores com escalas diferentes.
* A janela aparece no monitor onde está o ponteiro do mouse, na posição definida por `DialogPosition` (`0` Center, `1` BottomRight, `2` TopRight).
* O texto usa a fonte Segoe UI (Segoe UI Variable quando disponível).
* Em uma tela pequena ou com texto grande, o texto rola e os botões continuam visíveis.

## Contagem final e permanência da janela

`FinalCountdownVisibility` define o que o usuário pode fazer com a janela durante a contagem final:

| Valor | Nome | Efeito |
|---|---|---|
| `0` | `AlwaysVisible` | A contagem fica em primeiro plano, sem minimizar, e o fechamento da janela é ignorado. |
| `1` (padrão) | `AllowMinimize` | Fechar a janela a minimiza; ela pode permanecer minimizada. |
| `2` | `AllowCloseAndReopen` | Permite fechar; com `UiAutoRestore` habilitada (padrão), o agente reabre a janela em cerca de um minuto. |

A entrada global nunca é bloqueada. Fechar a janela não concede adiamento.

## Notificações toast

O toast usa o cenário *reminder*, que fica na tela até uma ação, com `NotificationPriority` = High (padrão) e na contagem final; com Urgent, usa o cenário *urgent* no Windows 11 versão 22H2 ou posterior. O botão *Abrir* leva à janela. O som segue `NotificationSound` (`Default`, `Silent` ou `Alarm`). Assistente de foco e Não Incomodar não são detectáveis: o Windows pode entregar o toast em silêncio. Veja [Notificações](Notificacoes).

## Recomendações para administradores

* Use contraste alto entre logotipo, banner e fundo e preencha o nome da empresa (`CompanyName`): um leitor de tela não lê o texto dentro de uma imagem.
* Evite mensagens longas: o texto da janela quebra linha, mas leitores de tela leem o conteúdo inteiro.
* Valide a experiência com o modo de pré-visualização em temas claro e escuro, alto contraste e escalas de 100%, 150% e 200%: `RebootManager.Diagnostics.exe preview --stage Critical --theme Dark`. Veja [CLI de diagnóstico](CLI-de-Diagnostico).
* Mantenha `ConfirmRestartNow` habilitada: ela evita reinicializações acidentais por teclado.

## Veja também

* [Identidade visual](Identidade-Visual)
* [Variáveis de mensagem](Variaveis-de-Mensagem)
* [Limitações conhecidas](Limitacoes-Conhecidas)
