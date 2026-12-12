# Perguntas frequentes

English: [FAQ](FAQ)

Respostas curtas às perguntas mais comuns de quem avalia ou administra o Reboot Manager, com links para as páginas que detalham cada assunto. As respostas descrevem o comportamento do código; quando algo não é documentado pela Microsoft ou não foi testado, a resposta diz isso.

## Segurança e comportamento padrão

**O produto vai reiniciar computadores assim que eu instalá-lo?**
Não. Sem política, `AuditMode = 1`, `ManagementMode = 1` e `MandatoryRestart = 0`: o produto só calcula prazos e registra logs, eventos e status. Veja [Modos de reinicialização](Modos-de-Reinicializacao).

**O que é preciso para que ele reinicie sozinho?**
Três configurações ao mesmo tempo: `ManagementMode = 2` (Enforce), `MandatoryRestart = 1` e `AuditMode = 0`. Além disso, a política precisa ser válida e nenhuma exceção ou janela pode estar segurando a reinicialização.

**Uma política errada pode reiniciar a frota?**
Uma política **inválida** nunca reinicia: o serviço usa a última política válida conhecida (ou os padrões de auditoria) e a reinicialização automática fica desligada. Uma política **válida** de imposição atribuída ao grupo errado reinicia; por isso, comece pequeno ([Estratégia de implantação](Estrategia-de-Implantacao)).

**Como paro tudo rapidamente?**
Defina `Enabled = 0` (ou remova a política, ou ligue `AuditMode = 1`). O serviço percebe a mudança em segundos, cancela uma contagem em andamento e não inicia mais agentes. Veja a tabela "Marcha à ré" em [Estratégia de implantação](Estrategia-de-Implantacao).

**Os scripts de Remediations reiniciam o computador?**
Nunca. Eles detectam, restauram o serviço ou pedem uma reavaliação. Veja [Intune: Correções](Intune-Correcoes).

**Um usuário comum pode burlar o produto?**
O produto não é inviolável: um **administrador local** pode parar o serviço, alterar o registro e os arquivos. Usuários comuns não têm permissão para isso (a pasta de dados e a chave de política são protegidas). Veja [Modelo de segurança](Modelo-de-Seguranca).

**Ele envia dados para a internet?**
Não há telemetria nem painel central. A única comunicação de rede opcional é a leitura de imagens de identidade visual em hosts permitidos pelo administrador. Veja [Privacidade](Privacidade).

## Uptime, Fast Startup e outras origens de reinicialização

**Suspender, hibernar, fazer logoff ou bloquear zera o ciclo?**
Não. Só uma nova sessão de kernel aceita (reinicialização ou desligamento completo) inicia um novo ciclo. Veja [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup).

**E o Fast Startup (Inicialização Rápida)?**
O produto nunca o desativa. Por padrão, um boot híbrido (desligar com Fast Startup) **não** inicia um novo ciclo; você pode aceitá-lo com `AcceptHybridShutdown = 1`. A detecção depende do evento 27 do Kernel-Boot, que não é documentado oficialmente.

**O produto cancela as reinicializações do Windows Update, do Intune ou do Configuration Manager?**
Não. Nunca chama `AbortSystemShutdown`. Essas reinicializações podem ocorrer antes do prazo e contam como boot válido. Veja [Integração com o Windows Update](Integracao-com-Windows-Update).

**Ele instala atualizações?**
Não. Quando há atualização pendente, pode pedir ao Windows que a instale durante a reinicialização que ele mesmo solicita (`SHUTDOWN_INSTALL_UPDATES`), se `CoordinateRestartRequests` e `DetectPendingRestart` estiverem habilitadas.

## Adiamentos e prazos

**Quantas vezes o usuário pode adiar?**
Por padrão, cinco vezes, em durações decrescentes de 8 h, 4 h, 2 h, 1 h e 30 min, sem ultrapassar o prazo. Veja [Estratégias de adiamento](Estrategias-de-Adiamento).

**Fechar a janela concede adiamento?**
Nunca. O lembrete volta após `NotificationRepeatMinutes` (padrão 30 minutos).

**Posso proibir adiamentos?**
Sim: `SnoozeStrategy = NoSnooze` ou `SnoozeEnabled = 0`. O usuário ainda pode reiniciar agora ou agendar.

**Os adiamentos são por usuário?**
Não, por dispositivo. Veja [Dispositivos compartilhados](Dispositivos-Compartilhados).

**Como o prazo é calculado?**
`MaximumUptimeHours` (padrão 168) a partir do último boot válido, com pisos de proteção (aviso mínimo, primeira instalação e carências pós-logon e pós-retorno). Veja [Prazos e contagem final](Prazos-e-Contagem-Final).

**O que acontece com um dispositivo que já está vencido?**
Um dispositivo que já nasce vencido recebe o aviso mínimo e a contagem final conforme `OverdueBehavior`; ele não é reiniciado sem aviso.

## Exceções e notificações

**O produto respeita apresentações e reuniões?**
Apresentações e aplicativos em tela cheia, sim, pelas APIs do Windows. Reuniões são detectadas por **heurística**: um aplicativo de reunião conhecido usando o microfone. Reuniões sem microfone ou em outros aplicativos não são detectadas. As exceções são limitadas por `MaximumExceptionMinutes` (padrão 120 min) por ciclo. Veja [Exceções e adiamentos automáticos](Excecoes).

**Ele detecta o Assistente de foco ou o Não incomodar?**
Não é possível detectá-los. O toast pode ser entregue em silêncio; a contagem final sempre usa a janela. Veja [Notificações](Notificacoes).

**Posso personalizar mensagens, cores e logotipo?**
Sim, nomes, cores, logotipo, banner, ícone, mensagens com 15 variáveis e links de suporte. Veja [Identidade visual](Identidade-Visual) e [Variáveis de mensagem](Variaveis-de-Mensagem).

**Quais idiomas a interface tem?**
Inglês (en-US) e português do Brasil (pt-BR). A política `Language` escolhe o idioma ou segue o idioma de exibição do Windows. Mensagens personalizadas são exibidas como escritas.

**A janela é acessível?**
Foi projetada para teclado, leitores de tela, alto contraste, temas claro e escuro e DPI por monitor, mas o repositório não traz um relatório de teste com tecnologias assistivas. Veja [Acessibilidade](Acessibilidade).

## Intune e Group Policy

**Por que o Intune só aceita o ADML em inglês?**
A importação de ADMX do Intune (em preview) aceita apenas o ADML en-US. O ADML pt-BR é para Group Policy. Veja [Intune: importação de ADMX](Intune-Importacao-ADMX).

**Preciso do Intune?**
Não. As políticas funcionam por Group Policy, e o `Install.ps1` pode ser executado por outra ferramenta de distribuição, como SYSTEM. O repositório documenta o app Win32 do Intune. Veja [Implantação via Group Policy](Implantacao-via-Group-Policy).

**O que preciso para usar Remediations?**
Licenças Windows Enterprise E3 ou E5, Education A3 ou A5 ou Windows VDA, execução como SYSTEM em 64 bits e saída de até 2048 caracteres. Veja [Intune: Correções](Intune-Correcoes).

**Como o Intune detecta o app?**
Pelo `Win32-app\Detect.ps1` do zip de arquivos do Intune (o mesmo para x64 e ARM64), que verifica o serviço, os binários e a versão. Veja [Intune: app Win32](Intune-App-Win32).

**Intune e GPO configurando o mesmo valor?**
Evite. O produto só lê o registro; a resolução do conflito não é definida por ele. Veja [Implantação via Group Policy](Implantacao-via-Group-Policy).

## Operação

**Como testo sem reiniciar um computador?**
Use `RebootManager.Diagnostics.exe simulate` (relógio virtual) e `preview` (janela com dados de exemplo). Veja [Testes e simulação](Testes-e-Simulacao).

**Como vejo o estado de um dispositivo?**
`RebootManager.Diagnostics.exe status`, `Get-Status.ps1` ou a chave `Status` do registro. Veja [Status e relatórios](Status-e-Relatorios).

**Onde ficam os logs?**
Na pasta de logs do Intune Management Extension, se existir, ou em `C:\ProgramData\Jornada365\RebootManager\Logs`. Veja [Registros de log](Registros-de-Log).

**Como atualizo ou removo?**
Reexecute o `Install.ps1` com o novo pacote (o ciclo é mantido) ou use o `Uninstall.ps1` (a política não é removida). Veja [Atualização e desinstalação](Atualizacao-e-Desinstalacao).

**Funciona em Windows Server ou ARM64?**
Não foi testado. O alvo suportado é Windows 10 22H2 e Windows 11 x64; há compilação ARM64 sem teste em hardware. Veja [Limitações conhecidas](Limitacoes-Conhecidas).

**Quanto espaço ocupa?**
O pacote autossuficiente tem cerca de 183 MB no win-x64 (medido no pacote 1.0.0; 78 MB compactado) (inclui os runtimes .NET e WPF); nada mais precisa ser instalado.

## Projeto

**Qual é a licença?**
MIT. O projeto foi criado por Sérgio Sant'Ana Júnior para a comunidade Jornada 365 e não é afiliado à Microsoft.

**Como relato um problema de segurança?**
Em particular, pelo GitHub Security Advisories, sem abrir issue pública. Veja [Modelo de segurança](Modelo-de-Seguranca).

**Como contribuo?**
Veja o [CONTRIBUTING.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CONTRIBUTING.md) e [Compilando o código](Compilando-o-Codigo). Nunca teste reinicializações em um computador real: use o simulador ou uma VM descartável.

## Veja também

* [Solução de problemas](Solucao-de-Problemas)
* [Limitações conhecidas](Limitacoes-Conhecidas)
* [Visão geral](Visao-Geral)
