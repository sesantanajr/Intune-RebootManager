# Limitações conhecidas

English: [Known Limitations](Known-Limitations)

Esta página reúne o que o Reboot Manager **não faz ou não consegue garantir**, com o motivo e o que fazer a respeito. A lista corresponde ao arquivo [`KNOWN_LIMITATIONS.md`](https://github.com/sesantanajr/Intune-RebootManager/blob/main/KNOWN_LIMITATIONS.md) do repositório, com explicações adicionais baseadas no comportamento do código. Conhecer estes limites ajuda a planejar a implantação e a evitar expectativas erradas. Quando o comportamento do Windows não é documentado pela Microsoft, a página diz isso e descreve a escolha conservadora do produto.

## Resumo

| # | Limitação | Impacto prático |
|---|---|---|
| 1 | Não é inviolável para administradores locais | O produto pode ser parado ou removido por um administrador. |
| 2 | O Intune aceita só o ADML en-US | No Intune as políticas aparecem em inglês. |
| 3 | A importação de ADMX do Intune é preview | Reenviar o mesmo namespace pode falhar. |
| 4 | Fast Startup depende do evento 27 do Kernel-Boot | Sem o evento, o boot híbrido não conta. |
| 5 | O tipo de desligamento vem de texto localizado | Idiomas fora da lista caem no caso "desconhecido". |
| 6 | Detecção de reunião é heurística | Reuniões sem microfone ou em outros aplicativos não são detectadas. |
| 7 | Assistente de foco e Não incomodar não são detectáveis | O toast pode ser entregue em silêncio. |
| 8 | Toasts precisam de AppUserModelID | Falhas usam a janela de contingência. |
| 9 | Reinicialização pendente é parcialmente heurística | Só a API do Windows Update é oficial. |
| 10 | Reinicializações de outras ferramentas nunca são canceladas | Podem ocorrer antes do prazo. |
| 11 | Um ciclo por dispositivo | Dispositivos compartilhados têm um único contador. |
| 12 | Sem telemetria e sem painel central | Relatórios dependem do Intune e de coleta própria. |
| 13 | Pacote autossuficiente grande | Cerca de 183 MB no win-x64 (medido no pacote 1.0.0; 78 MB compactado). |
| 14 | ARM64 sem teste em hardware | Compilado, mas não validado. |
| 15 | Servidor e LTSC 2019 ou anterior sem teste | Alvo: Windows 10 22H2 e Windows 11. |

## Detalhes

### 1. Não é inviolável para administradores locais

Um administrador local pode parar ou excluir o serviço e alterar o registro ou os arquivos. O produto **não tenta se ocultar nem se proteger** e não faz autorreparo fora dos componentes documentados. O que ele oferece é visibilidade: a correção de saúde e a conformidade personalizada detectam serviço parado, ausente ou política inválida. Veja [Modelo de segurança](Modelo-de-Seguranca) e [Intune: Correções](Intune-Correcoes).

### 2. O Intune aceita só o ADML en-US

O ADML em português funciona no Group Policy (Central Store ou `PolicyDefinitions` local). No Intune, os nomes e as descrições das políticas aparecem em inglês; a interface do usuário final continua localizada pela política `Language` ou pelo idioma de exibição do Windows. Veja [Intune: importação de ADMX](Intune-Importacao-ADMX).

### 3. A importação de ADMX do Intune é preview

Reenviar o mesmo namespace falha enquanto ele está em uso: exclua o arquivo antigo (se nenhum perfil o usa) ou use outra versão do namespace. A validação do XML feita no CI **não prova** que o seu tenant aceita o arquivo: teste a importação em um tenant de teste. Veja [Testes e simulação](Testes-e-Simulacao).

### 4. Fast Startup depende do evento 27 do Kernel-Boot

O Windows não documenta oficialmente o evento 27 do `Microsoft-Windows-Kernel-Boot`. Quando ele está ausente ou ilegível, um boot com Fast Startup não é reconhecido como reinicialização, o resultado conservador (o ciclo continua). O produto nunca desativa o Fast Startup. Veja [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup).

### 5. O tipo de desligamento vem do texto do evento 1074

O evento 1074 do `User32` descreve o tipo da parada em texto localizado. O produto reconhece palavras em inglês, português, espanhol, alemão, francês, italiano e holandês. Uma causa desconhecida é aceita como boot completo, porque uma nova sessão de kernel realmente começou. Em outros idiomas, a classificação pode cair em "causa desconhecida", sem prejuízo para o ciclo.

### 6. A detecção de reunião é heurística

O produto considera uma reunião provável quando um aplicativo de reunião conhecido (nomes que contêm `teams`, `zoom`, `webex`, `ciscocollabhost`, `atmgr`, `msteams` ou `ms-teams`) está usando o **microfone** agora. Outros aplicativos, ou reuniões sem uso do microfone, não são detectados. Nenhum conteúdo, título de janela, áudio ou vídeo é lido. Para proteger reuniões importantes, combine com `DeferDuringCriticalApps` e com as janelas de manutenção. Veja [Exceções e adiamentos automáticos](Excecoes).

### 7. Assistente de foco e Não incomodar não são detectáveis

Aplicativos de área de trabalho não têm uma API suportada para saber se o Assistente de foco ou o Não incomodar está ativo. O Windows entrega o toast em silêncio à central de notificações. No modo padrão (`ToastWithDialogFallback`), a janela de contingência **não** aparece nesse caso, porque o Windows considera o toast entregue. A **contagem final sempre usa a janela**, e você pode escolher `ToastAndDialog` ou `DialogOnly` para lembretes mais visíveis. Veja [Notificações](Notificacoes).

### 8. Toasts precisam de AppUserModelID

O serviço cria um atalho no menu Iniciar com o AppUserModelID `Jornada365.RebootManager` e o agente registra o nome e o ícone em `HKCU`. Se os dois falharem, o toast falha e a janela de contingência é usada. Processos elevados não conseguem exibir toasts; o agente nunca é elevado.

### 9. A detecção de reinicialização pendente é parcialmente heurística

Somente a API `Microsoft.Update.SystemInfo.RebootRequired` do Windows Update Agent é oficial. As chaves de registro `RebootRequired` (Windows Update) e `RebootPending` (Component Based Servicing) são convenções usadas pela comunidade: o produto as trata como sinal de reinicialização pendente, mas sem garantia da Microsoft. `PendingFileRenameOperations` é apenas registrada como heurística. Veja [Integração com o Windows Update](Integracao-com-Windows-Update).

### 10. Reinicializações de outras ferramentas nunca são canceladas

O Windows Update, o Intune e o Configuration Manager podem reiniciar o dispositivo antes do prazo do Reboot Manager. O produto não cancela nem adia essas reinicializações (`AbortSystemShutdown` nunca é chamado); a reinicialização conta como um boot válido e começa um novo ciclo.

### 11. Um ciclo por dispositivo

Em dispositivos compartilhados, todos os usuários conectados veem o mesmo ciclo (ou só o usuário do console, conforme a política). Os adiamentos são por dispositivo. Veja [Dispositivos compartilhados](Dispositivos-Compartilhados).

### 12. Sem telemetria e sem painel central

O relatório é local (registro de status, logs, Log de Eventos) e, para frotas, depende das Correções e da Conformidade personalizada do Intune. Não há envio de dados para um serviço do projeto. Veja [Status e relatórios](Status-e-Relatorios) e [Privacidade](Privacidade).

### 13. Tamanho do pacote

O pacote autossuficiente inclui os runtimes .NET e WPF e tem cerca de 183 MB no win-x64 (medido no pacote 1.0.0; 78 MB compactado). Considere o impacto na largura de banda do Intune e do ponto de distribuição.

### 14. ARM64

A compilação para ARM64 existe no script de build e no fluxo de release, mas nunca foi testada em hardware ARM64. Trate-a como não validada.

### 15. Windows Server e LTSC 2019 ou anterior

O alvo suportado é Windows 10 22H2 e Windows 11. Windows Server e Windows 10 LTSC 2019 ou anterior não foram testados. (O ADMX declara compatibilidade com Windows 10 versão 1809 ou posterior, Windows 11 e Windows Server 2019 ou posterior, o que descreve o ADMX, não um teste do produto.)

## Estado da validação

O repositório tem testes unitários, testes estáticos de scripts, validação do ADMX e um teste de ponta a ponta executado no runner do CI, que só usa o modo de auditoria e o perfil NotificationOnly. O arquivo `VALIDATION.md` do repositório é um rascunho, sem uma tabela de status final. Por isso, a validação em dispositivos reais, em outros idiomas do Windows, em Windows Server, em ARM64 e em um tenant do Intune **não está documentada como concluída** e deve ser feita por você em um piloto. Veja [Testes e simulação](Testes-e-Simulacao) e [Estratégia de implantação](Estrategia-de-Implantacao).

## Veja também

* [Perguntas frequentes](Perguntas-Frequentes)
* [Solução de problemas](Solucao-de-Problemas)
* [Modelo de segurança](Modelo-de-Seguranca)
