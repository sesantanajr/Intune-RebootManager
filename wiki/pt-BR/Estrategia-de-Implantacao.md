# Estratégia de implantação

English: [Rollout Strategy](Rollout-Strategy)

Introduza o produto em três etapas: **observar, lembrar, reiniciar**. Cada etapa muda só a política, então você sempre pode voltar. As quantidades de computadores e de dias são sugestões; o resto vem de como o produto funciona.

## As etapas

| Etapa | Política | As pessoas veem | Reinicia sozinho | Avance quando |
|---|---|---|---|---|
| 0. Preparar | – | Nada | Não | Pacote, textos e imagens estiverem testados em um computador seu |
| 1. Observar | Nenhuma: o padrão só observa | Nada | Não | O serviço rodar em todos, e você souber quantos computadores estão vencidos |
| 2. Lembrar | Perfil NotificationOnly | Lembretes que podem adiar | Não | Os textos forem entendidos, os lembretes aparecerem e a central de serviços estiver pronta |
| 3. Reiniciar, piloto | Perfil Balanced (ou o seu) | Lembretes, depois uma contagem | No prazo final | Um ciclo inteiro passar sem surpresas |
| 4. Reiniciar, todos | A mesma, em grupos cada vez maiores | Como antes | No prazo final | – |

Todos os perfis com os valores: [Perfis de referência](Perfis-de-Referencia).

### 0. Preparar

1. Instale o pacote em um computador de teste, à mão ([Intune: app Win32](Intune-App-Win32)).
2. Veja cada lembrete com os seus textos e imagens: `RebootManager.Diagnostics.exe preview --stage Warning`. Nada é reiniciado ([CLI de diagnóstico](CLI-de-Diagnostico)).
3. Simule duas semanas com o seu perfil: `RebootManager.Diagnostics.exe simulate --profile Balanced --days 14`.
4. Decida o que mais você precisa: [exceções](Excecoes), uma [janela de manutenção](Janelas-de-Manutencao), uma política separada para [computadores compartilhados](Dispositivos-Compartilhados).

### 1. Observar

Implante o aplicativo **sem política**. Depois de alguns dias, os relatórios mostram por quanto tempo os computadores realmente ficam ligados ([Intune: Correções](Intune-Correcoes), [Status e relatórios](Status-e-Relatorios)). `Overdue` significa: este computador seria reiniciado na etapa 3. Se muitos estiverem vencidos, olhe primeiro a *Inicialização Rápida*: com ela, *Desligar* não é uma reinicialização ([Detecção de boot](Deteccao-de-Boot-e-Fast-Startup)).

### 2. Lembrar

Atribua o NotificationOnly a um grupo piloto com pessoas de áreas diferentes. Nenhum computador reinicia sozinho nesta etapa. Observe as perguntas à central de serviços e os eventos 1202 (o lembrete não pôde ser mostrado) e 1204 (lembrete ignorado).

### 3. Reiniciar

Três configurações juntas permitem reinicializações automáticas: `ManagementMode = 2`, `MandatoryRestart = 1`, `AuditMode = 0` ([Modos de reinicialização](Modos-de-Reinicializacao)). Os perfis Relaxed, Balanced, Strict, Critical e SharedDevices as contêm. Comece com um grupo pequeno e espere um ciclo inteiro: sete dias com o Balanced. Depois olhe os eventos:

| Evento | Significado |
|---|---|
| 1600, depois 1601 | Pedida e confirmada. É o que você quer ver |
| 1602 | O Windows não reiniciou, muitas vezes por causa de um aplicativo com trabalho não salvo |
| 1603 | Várias reinicializações em pouco tempo: as automáticas ficam bloqueadas por 24 horas. Procure a causa |
| 1101 | A política é inválida. Nada é reiniciado até ela ser corrigida |

### 4. Todos os computadores

Aumente os grupos, com alguns dias entre um e outro. Mantenha a correção de saúde ligada: ela mostra onde o serviço não está rodando.

## Avise as pessoas antes

Envie uma mensagem antes da etapa 2. Um texto para começar, com os valores do Balanced:

> **O seu computador vai lembrar você de reiniciar**
>
> O Windows precisa ser reiniciado de tempos em tempos, para concluir atualizações e continuar funcionando bem. A partir de *data*, o seu computador vai lembrar você quando a última reinicialização tiver mais de cinco dias.
>
> * Você escolhe o momento: *Reiniciar agora*, *Agendar* ou *Adiar* (até cinco vezes). Fechar o lembrete não adia.
> * Depois de sete dias o computador reinicia sozinho, ou antes: depois do seu último adiamento. Antes disso aparece uma contagem de 15 minutos. Salve o seu trabalho quando ela aparecer.
> * Use *Reiniciar*, não *Desligar*: depois de *Desligar*, o Windows muitas vezes só continua de onde estava.
>
> Dúvidas? *Central de serviços, telefone, endereço*

Deixe de fora o segundo ponto durante a etapa 2. Ponha o contato também na política (`SupportUrl`, `SupportEmail`, `SupportPhone`), para que cada lembrete o mostre ([Identidade visual](Identidade-Visual)).

## Parar ou voltar

| Você quer | Defina | Efeito |
|---|---|---|
| Sem reinicializações automáticas, mas com lembretes | `ManagementMode = 1` | Uma contagem em andamento é cancelada |
| Só observar | `AuditMode = 1`, ou remova a política | Os lembretes também param |
| Tudo desligado | `Enabled = 0` | Nada é mostrado, contado ou reiniciado |
| Remover o produto | [Atualização e desinstalação](Atualizacao-e-Desinstalacao) | |

O serviço reage cerca de dez segundos depois que o computador recebe a política, e nenhuma reinicialização automática começa nesse meio-tempo; quanto a entrega demora depende do Intune ou da Política de Grupo. Só uma reinicialização que o Windows já aceitou não pode mais ser parada.

## Depois do piloto

| Você vê | Mude |
|---|---|
| As pessoas adiam até o fim | Uma lista menor de adiamentos ([Estratégias de adiamento](Estrategias-de-Adiamento)) |
| Reinicializações em má hora | Uma janela de manutenção ou horário ativo ([Janelas de manutenção](Janelas-de-Manutencao)) |
| A contagem surpreende quem volta de férias | `OverdueBehavior` e as carências ([Prazos e contagem final](Prazos-e-Contagem-Final)) |
| Os lembretes não são notados | `NotificationMode` e `NotificationPriority` ([Notificações](Notificacoes)) |
