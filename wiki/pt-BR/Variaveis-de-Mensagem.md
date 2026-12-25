# Variáveis de mensagem

English: [Message Variables](Message-Variables)

Títulos, mensagens, rodapé e rótulos de botão aceitam **15 variáveis** entre chaves, preenchidas pelo agente com dados do dispositivo e do ciclo. Esta página lista cada variável, mostra onde elas são aceitas e descreve as regras de texto (somente texto simples, limite de tamanho e quebra de linha).

## As 15 variáveis

| Variável | Valor |
|---|---|
| `{CompanyName}` | Valor de `CompanyName`. |
| `{DepartmentName}` | Valor de `DepartmentName`. |
| `{UserName}` | Nome do usuário da sessão (`Environment.UserName`), sem o domínio. |
| `{ComputerName}` | Nome do computador (`Environment.MachineName`). |
| `{UptimeDays}` | Dias inteiros desde o último boot válido do ciclo. |
| `{UptimeHours}` | Horas inteiras do ciclo. |
| `{UptimeMinutes}` | Minutos inteiros do ciclo. |
| `{LastBootDate}` | Data e hora curtas do último boot válido, no fuso local e no formato do idioma da interface. |
| `{Deadline}` | Data e hora curtas do prazo. Quando não há prazo, o texto "Sem reinicialização automática". |
| `{RemainingTime}` | Tempo restante até o prazo, em forma compacta (por exemplo "2 d 4 h", "3 h 05 min" ou "12 min"). Vazio quando não há prazo. |
| `{RemainingSnoozes}` | Adiamentos restantes. "Sem limite" quando a estratégia não limita a quantidade. |
| `{NextSnooze}` | Duração do próximo adiamento (por exemplo "30 minutos", "1 hora", "4 horas", "1 dia"). Vazio quando não há adiamento. |
| `{Countdown}` | Tempo restante da contagem final: "M:SS" abaixo de 10 minutos (por exemplo "4:09"), e "N min" ou "N h NN min" acima disso. Vazio fora da contagem final. |
| `{SupportEmail}` | Valor de `SupportEmail`. |
| `{SupportPhone}` | Valor de `SupportPhone`. |

Os nomes diferenciam maiúsculas de minúsculas. Os valores de uptime e prazo são recalculados continuamente, então a contagem permanece atual entre as atualizações do serviço.

## Onde as variáveis são aceitas

| Política | Valor de registro | Estágio ou local | Limite |
|---|---|---|---|
| Configurar o Título da Notificação | `NotificationTitle` | Título do toast e do conteúdo da janela, em todos os estágios | 200 caracteres |
| (mesma política) | `WindowTitle` | Barra de título da janela e barra de tarefas; vazio mostra `ApplicationDisplayName` | 200 caracteres |
| Configurar a Mensagem Inicial | `InitialMessage` | Estágio Normal | 1024 caracteres |
| Configurar a Mensagem de Atenção | `WarningMessage` | Estágio Warning | 1024 caracteres |
| Configurar a Mensagem Crítica | `CriticalMessage` | Estágio Critical (sem adiamentos ou prazo próximo) | 1024 caracteres |
| Configurar a Mensagem da Contagem Final | `FinalCountdownMessage` | Contagem final | 1024 caracteres |
| Configurar o Rodapé | `FooterMessage` | Rodapé da janela | 1024 caracteres |
| Configurar o Texto do Botão Reiniciar | `RestartNowButtonText` | Botão *Reiniciar agora* | 40 caracteres |
| Configurar o Texto do Botão Adiar | `SnoozeButtonText` | Botão de adiamento; o texto interno é "Adiar {duração}", por exemplo "Adiar 4 horas" | 40 caracteres |
| Configurar o Texto do Botão Agendar | `ScheduleButtonText` | Botão *Agendar* | 40 caracteres |
| Configurar o Texto do Botão de Suporte | `SupportButtonText` | Link de suporte | 40 caracteres |

Campo vazio usa o texto interno do idioma. As mensagens personalizadas são exibidas exatamente como configuradas, sem tradução.

## Regras do texto

* **Somente texto simples.** O resultado só é atribuído a propriedades de texto (por exemplo `TextBlock.Text`, e nós de texto do toast montados pelo DOM XML). Nada é interpretado como HTML, XAML ou código.
* **Quebra de linha:** use a sequência de dois caracteres `\n`.
* **Caracteres de controle** são removidos do resultado e dos valores das variáveis.
* **Limite de saída:** 4096 caracteres por texto, depois da substituição.
* **Variável desconhecida:** um nome entre chaves que não está na lista é exibido como digitado, e o validador registra um aviso ("Unknown variable {nome} is shown as typed"). Uma chave sem nome ou sem fechamento é tratada como texto.
* **Chaves literais:** como só os 15 nomes são substituídos, textos com chaves que não formam uma dessas variáveis permanecem como estão.

## Exemplos

Mensagem de aviso:

```text
Olá, {UserName}. O computador {ComputerName} está ligado há {UptimeDays} dias.\nReinicie antes de {Deadline} ({RemainingTime} restantes). Adiamentos restantes: {RemainingSnoozes}.
```

Contagem final:

```text
O computador será reiniciado em {Countdown}.\nSalve seu trabalho agora. Dúvidas: {SupportEmail} ou {SupportPhone}.
```

Rótulo do botão de adiamento:

```text
Adiar por {NextSnooze}
```

Rodapé:

```text
{CompanyName} · {DepartmentName}
```

O valor guardado no registro contém os dois caracteres `\` e `n`; é o agente que os converte em quebra de linha ao montar o texto.

## Textos internos que usam variáveis

| Chave | Texto padrão (pt-BR) |
|---|---|
| Mensagem do estágio Normal | O computador está ligado há {UptimeDays} dias sem reiniciar. Reinicie quando for conveniente para concluir atualizações e manter o bom funcionamento. (Nos dois primeiros dias: "há {UptimeHours} horas".) |
| Mensagem do estágio Warning | O computador precisa ser reiniciado. Salve seu trabalho e reinicie antes de {Deadline}. |
| Mensagem Critical (automática) | O computador será reiniciado automaticamente em {Deadline}. Salve seu trabalho e reinicie agora para escolher o momento. |
| Mensagem Critical (somente notificar) | O computador está com a reinicialização atrasada. Salve seu trabalho e reinicie assim que possível. |
| Mensagem FinalCountdown | O computador será reiniciado em {Countdown}. Salve seu trabalho e feche os aplicativos agora. |

Veja a lista completa de estágios em [Notificações](Notificacoes).

## Boas práticas

* Mantenha as mensagens curtas e use `{Deadline}` e `{Countdown}` para dar a informação que o usuário precisa para agir.
* Não coloque dados sensíveis nas mensagens: o texto é exibido na tela e um toast pode ficar na central de notificações do Windows.
* Valide com `RebootManager.Diagnostics.exe validate-policy` para ver avisos de variáveis desconhecidas. Veja [CLI de diagnóstico](CLI-de-Diagnostico).
* Use `preview` para ver o resultado. Veja [Testes e simulação](Testes-e-Simulacao).

## Veja também

* [Identidade visual](Identidade-Visual)
* [Referência de políticas](Referencia-de-Politicas)
