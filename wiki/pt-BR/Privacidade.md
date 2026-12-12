# Privacidade

English: [Privacy](Privacy)

O Reboot Manager foi projetado para coletar o mínimo necessário para decidir **quando avisar e quando reiniciar**, e para guardar tudo **localmente**. Esta página descreve quais dados o produto lê e grava, onde ficam, quem consegue lê-los, por quanto tempo permanecem e o que **nunca** é coletado. O produto não tem telemetria e não envia dados para a internet nem para um serviço do projeto. A página descreve o comportamento do software; ela não é um parecer jurídico nem substitui a avaliação da sua organização (por exemplo, para a LGPD ou o RGPD).

## Resumo

| Pergunta | Resposta |
|---|---|
| O produto envia dados para fora do dispositivo? | **Não.** Sem telemetria e sem painel central. O único tráfego de rede opcional é a leitura de imagens de identidade visual de um host permitido pelo administrador. |
| Ele lê conteúdo de documentos, reuniões, janelas, áudio ou vídeo? | **Não.** |
| Onde ficam os dados? | No próprio dispositivo: pasta de dados, registro, Log de Eventos do Windows. |
| Quem lê os logs, o estado e os diagnósticos? | Administradores e SYSTEM, na pasta do produto. O status no registro herda as permissões padrão de `HKLM\SOFTWARE`. |
| O diagnóstico exportado é anonimizado? | Por padrão, com limites. Veja [Exportando diagnósticos](Exportando-Diagnosticos). |

## Dados que o produto grava

| Dado | Onde | Conteúdo | Quem lê |
|---|---|---|---|
| Estado do ciclo | `C:\ProgramData\Jornada365\RebootManager\State` | Horários do último boot válido, contadores de adiamento, prazos, histórico curto de reinicializações (até 50 registros e 7 dias), identificador do ciclo e o nome do usuário da última ação | Administradores e SYSTEM |
| Logs | `...\Logs` ou a pasta de logs do Intune Management Extension | Decisões, notificações exibidas, falhas, usuário e sessão envolvidos, nome do computador. Sem conteúdo | Administradores e SYSTEM na pasta do produto; a pasta do Intune mantém as permissões que já tinha |
| Status | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | Estado, estágio, uptime do ciclo, prazo, adiamentos, validade da política | Permissões padrão de `HKLM\SOFTWARE` |
| Log de Eventos | Log Aplicativo, origem `Jornada365-RebootManager` | Os mesmos eventos principais dos logs | Conforme as permissões do log Aplicativo |
| Cache de imagens | `...\Cache` | Cópias validadas de logotipo, banner e ícone | Usuários leem (para exibir a janela) |
| Registro do toast (por usuário) | `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` | Nome de exibição e caminho do ícone | O próprio usuário |
| Diagnósticos exportados | `...\Diagnostics` | Veja [Exportando diagnósticos](Exportando-Diagnosticos) | Administradores e SYSTEM |

O texto das notificações pode conter dados que **você** configurou, como o nome do usuário (`{UserName}`) e do computador (`{ComputerName}`); eles aparecem na tela do usuário, mas não são enviados a nenhum lugar. Veja [Variáveis de mensagem](Variaveis-de-Mensagem).

## Sinais de contexto lidos

O produto lê apenas sinais binários (sim ou não) para decidir se segura a contagem. As políticas de exceção (apresentação, tela cheia, reunião, bateria e aplicativos críticos) definem se cada sinal **é usado** na decisão. O código do agente lê os sinais de apresentação, tela cheia e microfone a cada verificação, independentemente dessas políticas; não há política que desative a leitura em si.

| Sinal | Como é obtido | O que é lido |
|---|---|---|
| Apresentação e tela cheia | `SHQueryUserNotificationState` (API do Windows) | Somente o estado, sem identificar aplicativo nem conteúdo. |
| Reunião | Chave de consentimento do microfone do usuário (`HKCU\...\CapabilityAccessManager\ConsentStore\microphone`) | Verifica se um aplicativo de reunião conhecido (Teams, Zoom, Webex e semelhantes, pelo nome da entrada) está usando o microfone **agora**. **Não** lê áudio, vídeo, título de janela, participantes nem conteúdo. |
| Bateria | `GetSystemPowerStatus` | Percentual e se está na bateria. |
| Aplicativos críticos | Lista de nomes de processo em execução | Somente é comparada com a lista que você configura; apenas o nome que casar é citado no motivo de deferimento. |
| Sessões | Sessões de terminal do Windows | Nome do usuário, sessão, se é console ou remota, se está bloqueada. |
| Reinicialização pendente | API do Windows Update e chaves do registro | Se há reinicialização pendente. |
| Eventos de boot | Logs Sistema (6005, 6006, 6008, 1074, 27, 41) | Horários e tipo de desligamento, para classificar o boot. |

## O que nunca é coletado

* Conteúdo de documentos, e-mails, mensagens, reuniões, tela ou teclado.
* Áudio e vídeo (nem o microfone ou a câmera são abertos).
* Títulos de janela e histórico de navegação.
* Credenciais, tokens e senhas (o produto não as armazena).
* Dados enviados a terceiros: **não há telemetria**.

## Retenção

| Dado | Retenção |
|---|---|
| Logs em arquivo | Rotação em `MaxLogSizeMB` (padrão 5 MB); arquivos rotacionados são apagados após `LogRetentionDays` (padrão 30). |
| Histórico de reinicializações no estado | Até 50 registros e 7 dias. |
| Status no registro | Substituído a cada avaliação; apagado se `ComplianceReporting` for desabilitada ou o produto, desinstalado. |
| Log de Eventos | Segue a política de tamanho e retenção do log Aplicativo do Windows. |
| ZIPs de diagnóstico | Ficam até alguém os remover. |
| Desinstalação | `Uninstall.ps1` remove estado, cache e a chave do produto; `-RemoveAllData` remove também logs, diagnósticos e a origem de eventos. A chave `HKCU` do toast não é removida pelo script. |

Veja [Atualização e desinstalação](Atualizacao-e-Desinstalacao) e [Registros de log](Registros-de-Log).

## Anonimização dos diagnósticos

O `Export-Diagnostics.ps1` substitui por padrão e-mails (`<email>`), endereços IPv4 (`<ipv4>`), SIDs de usuário (`<user-sid>`), nome do computador (`<computer>`), domínio (`<domain>`) e nomes de usuário (`<user>`), com limites descritos em [Exportando diagnósticos](Exportando-Diagnosticos). Trate o ZIP como confidencial e revise antes de enviar.

## Recomendações para quem implanta

* Informe os usuários sobre o produto e o que ele faz (veja a sugestão de comunicação em [Estratégia de implantação](Estrategia-de-Implantacao)).
* Use `SupportEmail`, `SupportPhone` e `SupportUrl` corporativos, sem dados pessoais de pessoas.
* Evite colocar dados pessoais em mensagens personalizadas.
* Se a sua organização não aceitar a leitura da chave de consentimento do microfone, avalie isso antes da implantação: o repositório não oferece uma política que desative essa leitura (`DeferDuringMeetings` apenas deixa de usar o resultado).
* Se registrar o produto em inventário de tratamento de dados, descreva o que está nesta página e em [Modelo de segurança](Modelo-de-Seguranca).

## Veja também

* [Modelo de segurança](Modelo-de-Seguranca)
* [Status e relatórios](Status-e-Relatorios)
* [Limitações conhecidas](Limitacoes-Conhecidas)
