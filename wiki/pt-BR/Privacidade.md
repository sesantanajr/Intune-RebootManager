# Privacidade

English: [Privacy](Privacy)

O produto trabalha no computador e não envia nada para fora: sem telemetria, sem conta, sem serviço do projeto. Esta página lista o que ele lê e guarda, para os seus registros (por exemplo, da LGPD). Ela descreve o software; não é um parecer jurídico.

## O que fica guardado no computador

| Dado | Onde | Quem pode ler | Por quanto tempo |
|---|---|---|---|
| O ciclo: horários da última reinicialização, adiamentos usados, prazos, reinicializações pedidas nos últimos 7 dias. Sem nomes | `C:\ProgramData\Jornada365\RebootManager\State` | Administradores | Até o produto ser removido |
| Logs: decisões, lembretes e respostas, com os nomes do computador e da pessoa | Pasta dos logs do Intune ou `Logs` do produto ([Registros de log](Registros-de-Log)) | A pasta do produto: administradores. A pasta do Intune: conforme está configurada lá | 30 dias (`LogRetentionDays`) |
| Eventos, também com esses nomes | Log Aplicativo do Windows | Como o log Aplicativo | Como o log Aplicativo |
| Status: estado, tempo ligado, prazo, adiamentos. Sem nomes | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | Todos os usuários | Gravado de novo a cada avaliação. `ComplianceReporting = 0` o remove |
| As suas imagens | `…\RebootManager\Assets` e `Cache` | Todos os usuários | Até o produto ser removido (`Assets`: com `-RemoveAllData`) |
| Nome e imagem das notificações | `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` de cada usuário | Esse usuário | Até o produto ser removido, para quem estiver conectado nesse momento |
| Exportações para o suporte | `…\RebootManager\Diagnostics`, só quando você as cria ([Exportando diagnósticos](Exportando-Diagnosticos)) | Administradores | Até você apagar |

O `Uninstall.ps1` mantém logs, exportações e imagens; `-RemoveAllData` remove também esses ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)).

## O que é lido para decidir

| Leitura | Para quê | Só é lido se |
|---|---|---|
| Registros do log do Sistema sobre partidas e paradas do Windows | Saber se foi uma reinicialização de verdade ([Detecção de boot](Deteccao-de-Boot-e-Fast-Startup)) | Sempre |
| Quem está conectado, no local ou a distância, e se a tela está bloqueada | Mostrar lembretes e escolher o momento | Sempre |
| Se o Windows espera uma reinicialização | O aviso no lembrete e o prazo menor | `DetectPendingRestart` (ligado) |
| Se há uma apresentação ou um aplicativo em tela cheia. Não qual | Esperar | `DeferDuringPresentation` (ligado) ou `DeferDuringFullScreen` (desligado) |
| Se o Teams, o Zoom ou o Webex está usando o microfone, na lista que o Windows mantém para as configurações de privacidade | Esperar durante uma reunião | `DeferDuringMeetings` (ligado) |
| Bateria | Esperar | Sempre. Por padrão, conta abaixo de 20 % (`MinimumBatteryPercent`) |
| Nomes dos programas em execução, comparados com a sua lista | Esperar por aplicativos críticos | `DeferDuringCriticalApps` (desligado) |

## O que nunca é lido

Documentos, e-mails, mensagens, títulos e conteúdo de janelas, tela, teclado, navegador, som, imagem, participantes ou assunto de uma reunião. O produto não guarda senhas, tokens nem chaves.

## Rede

Nenhuma é necessária. Duas coisas podem usá-la, e só se você configurar:

* Imagens de um endereço seu: `https`, só de hosts que você listar, desligado por padrão ([Identidade visual](Identidade-Visual)).
* O link de suporte: abre no navegador ou no programa de e-mail quando a pessoa clica nele.

O Intune guarda o que as suas correções e scripts de conformidade devolvem: o estado, o tempo ligado e versões, sem nomes ([Intune: Correções](Intune-Correcoes), [Conformidade personalizada](Intune-Conformidade-Personalizada)).

## A sua parte

* Avise as pessoas sobre os lembretes antes que o primeiro apareça ([Estratégia de implantação](Estrategia-de-Implantacao) traz um texto).
* Use contatos da central de serviços em `SupportPhone` e `SupportEmail`, não os de uma pessoa.
* Leia uma exportação antes de entregá-la. Textos da sua própria política não são anonimizados.
* Se a sua organização não quer que a lista do microfone seja lida, defina `DeferDuringMeetings = 0`.
