# Perguntas frequentes

English: [FAQ](FAQ)

Respostas curtas às perguntas mais comuns de administradores, cada uma com um link para a página que explica o assunto.

## Geral

**Instalar o produto reinicia computadores?**
Não. Sem política, ele só observa. A reinicialização automática exige `ManagementMode = 2` (Enforce), `MandatoryRestart = 1` e `AuditMode = 0` ao mesmo tempo ([Modos de reinicialização](Modos-de-Reinicializacao)).

**Onde eu baixo?**
Na página [Baixar](Baixar): um `.intunewin` para todos os computadores e um zip com ADMX/ADML e os scripts do Intune.

**Quais versões do Windows têm suporte?**
Windows 10 a partir da versão 1809 (também LTSC 2019 e 2021) e Windows 11 em x64, e Windows 11 em ARM64. O instalador confere isso. O Windows Server não é um alvo, embora os testes automáticos também rodem nele ([Requisitos](Requisitos)).

**Os computadores precisam de um runtime?**
Não. Os programas usam o .NET Framework 4.7.2 ou posterior, que faz parte dessas versões do Windows e é atualizado pelo Windows Update.

**Qual é o tamanho?**
2 MB instalado, 1 MB para baixar. A versão 1.0 precisava de 182 MB, porque trazia a própria cópia do .NET.

**É escrito em Rust?**
Não, em C#. A reescrita foi analisada para a versão 2.0: os motivos estão no [ADR 0001](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0001-runtime.md) (com resumo em português).

**Precisa de acesso à internet? Envia dados?**
Não e não. Não há telemetria e nada é baixado. Só imagens opcionais de identidade visual são lidas, de hosts que você lista ([Privacidade](Privacidade), [Identidade visual](Identidade-Visual)).

**Tem suporte da Microsoft?**
Não. É um projeto independente de código aberto (licença MIT) para a comunidade Jornada 365.

## Implantação

**Quais recursos do Intune são usados?**
Um app Win32 e uma importação de ADMX; opcionalmente, Correções (Remediations) e conformidade personalizada ([Implantação no Intune passo a passo](Implantacao-no-Intune-Passo-a-Passo)).

**Posso usar Política de Grupo ou outra ferramenta?**
Sim. As políticas funcionam por Política de Grupo ([Implantação via Política de Grupo](Implantacao-via-Group-Policy)), e o `Install.ps1` funciona com qualquer ferramenta que o inicie como SYSTEM ou administrador ([Referência dos scripts](Referencia-dos-Scripts)).

**Por que as configurações aparecem em inglês no Intune?**
A importação de ADMX do Intune só aceita textos em inglês. Os lembretes continuam no idioma do usuário, português ou inglês ([Intune: importação de ADMX](Intune-Importacao-ADMX)).

**O Intune e a Política de Grupo definem o mesmo valor. Quem vence?**
Evite. O produto lê uma única chave de registro e não tem como saber quem a gravou.

**Os programas e scripts são assinados?**
Não. Você pode conferir de onde vêm ([Baixar](Baixar#conferir-o-download)) e assinar a sua própria compilação com o seu certificado ([Compilando o código](Compilando-o-Codigo)).

**As Correções exigem licença?**
Sim: a Microsoft exige Windows Enterprise E3/E5, Education A3/A5 ou Windows VDA para as Correções. Elas são opcionais ([Intune: Correções](Intune-Correcoes)).

**Como atualizo da versão 1.0? Preciso importar as políticas de novo?**
Adicione a versão 2.0.0 como um app que substitui a 1.0.0, sem desinstalá-la. As políticas podem ficar como estão ([Novidades](Novidades), [Atualização e desinstalação](Atualizacao-e-Desinstalacao)).

## Comportamento

**Como o tempo é medido?**
Desde a última reinicialização que conta, com um relógio que não depende da data e hora do computador. Mudar o relógio ou o fuso nunca move um prazo. A suspensão conta por padrão (`UptimeCalculation = 0`).

**O que conta como reinicialização?**
Tudo o que inicia o Windows do zero: uma reinicialização, um desligamento completo (`AcceptFullShutdown = 1`, padrão), uma falha ou uma queda de energia. Uma reinicialização do Windows Update, do Intune ou do Configuration Manager também conta. Suspender, hibernar, sair da conta e bloquear não contam ([Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)).

**E a Inicialização Rápida (Fast Startup)?**
*Desligar* com a Inicialização Rápida mantém o próprio Windows na memória; por isso, não conta por padrão. O produto nunca a desativa. Com `AcceptHybridShutdown = 1` essas partidas contam, embora atualizações possam ficar sem terminar.

**Os usuários podem adiar para sempre?**
Não. Por padrão, podem adiar cinco vezes, por 8 h, 4 h, 2 h, 1 h e 30 min, e nunca além do prazo. Fechar a janela não é um adiamento: o lembrete volta ([Estratégias de adiamento](Estrategias-de-Adiamento)).

**Como é um ciclo normal?**
Com os valores padrão: primeiro lembrete após 120 horas, prazo após 168 horas, contagem de 15 minutos. Quem adia todas as vezes chega à contagem após cerca de 135,5 horas ([Como funciona o ciclo](Como-Funciona-o-Ciclo)).

**Por que o horário no lembrete muda?**
O lembrete mostra o momento da reinicialização. O último adiamento o deixa mais próximo, porque a reinicialização vem logo depois dele. Um logon, um retorno da suspensão pouco antes dele ou uma política com mais tempo o levam para mais tarde ([Prazos e contagem final](Prazos-e-Contagem-Final)).

**E se ninguém estiver conectado no prazo?**
Por padrão, o computador reinicia sem contagem. `NoUserBehavior = 1` espera um usuário ([Prazos e contagem final](Prazos-e-Contagem-Final)).

**E se várias pessoas estiverem conectadas?**
Todas recebem os lembretes e veem a contagem. No fim, o computador reinicia para todas ([Dispositivos compartilhados](Dispositivos-Compartilhados)).

**E se alguém tiver trabalho não salvo?**
Os aplicativos podem perguntar, e o Windows espera. Um aplicativo que não responde pode segurar a reinicialização; o serviço então tenta de novo. Só `RestartBehavior = 2` fecha os aplicativos à força, e aí o trabalho não salvo se perde ([Modos de reinicialização](Modos-de-Reinicializacao)).

**Ele reinicia durante uma reunião ou apresentação?**
Apresentações e reuniões (reconhecidas por um aplicativo de reunião conhecido que usa o microfone) seguram a reinicialização que vem depois do último adiamento, por padrão por até 120 minutos em cada ciclo. O prazo absoluto (168 horas por padrão) não espera por elas, a menos que você defina `DeadlinePrecedence = 1` ([Exceções e adiamentos automáticos](Excecoes)).

**Posso limitar as reinicializações à noite?**
Sim, com uma janela de manutenção. Por padrão, o prazo absoluto é mais forte que a janela; `DeadlinePrecedence = 1` muda isso ([Janelas de manutenção](Janelas-de-Manutencao)).

**Ele cancela reinicializações do Windows Update?**
Não. Nunca cancela uma reinicialização do Windows Update, do Intune ou do Configuration Manager ([Integração com o Windows Update](Integracao-com-Windows-Update)).

**Alguém pode fugir da reinicialização agendando um desligamento para o ano que vem?**
Não por muito tempo. Enquanto há outro desligamento agendado, o Windows pode recusar o serviço (erro 1190). O serviço espera até 24 horas por esse desligamento e depois toma o lugar dele. Só um computador com várias pessoas conectadas é exceção ([Limitações conhecidas](Limitacoes-Conhecidas)).

**O que acontece quando a política é inválida?**
Os lembretes continuam com a última política válida, `PolicyValid` fica em 0 e nada reinicia automaticamente até a correção. Sem uma política válida anterior valem os padrões: o produto só observa ([Solução de problemas](Solucao-de-Problemas)).

**Como paro tudo rapidamente?**
Defina `AuditMode = 1` ou `Enabled = 0`. O serviço aplica cerca de dez segundos depois que o dispositivo recebe a política e interrompe uma contagem em andamento ([Estratégia de implantação](Estrategia-de-Implantacao)).

**Posso mudar os textos, as cores e o logotipo?**
Sim: nomes, cores, logotipo, banner, ícone, textos com 15 variáveis e contatos de suporte ([Identidade visual](Identidade-Visual), [Variáveis de mensagem](Variaveis-de-Mensagem)).

**É acessível?**
A janela aceita teclado, leitores de tela, alto contraste, tema claro e escuro e diferentes escalas de tela ([Acessibilidade](Acessibilidade)).

## Operação

**Como vejo o estado de um computador?**
`Get-Status.ps1`, `RebootManager.Diagnostics.exe status` ou a chave de status no registro ([Status e relatórios](Status-e-Relatorios)).

**Por que um computador não reiniciou?**
O `RebootManager.Diagnostics.exe status` diz em palavras: a linha *Automatic restart* conta o que a política permite, e a linha *Deferral*, o que segura a reinicialização agora. O evento 1602 traz a resposta do Windows quando ele recusou ([Solução de problemas](Solucao-de-Problemas)).

**Onde ficam os logs?**
`J365-RebootManager-*.log`, junto dos logs do Intune ou na pasta `Logs` do produto, e o log de eventos de Aplicativo ([Registros de log](Registros-de-Log), [IDs de evento](IDs-de-Evento)).

**Como testo uma configuração sem risco?**
Com `simulate` e `preview` da ferramenta de diagnóstico: nenhum dos dois pode reiniciar nada ([Testes e simulação](Testes-e-Simulacao)).

**Como coleto dados para o suporte?**
Com `Export-Diagnostics.ps1`. Por padrão, ele troca nomes de computadores e usuários ([Exportando diagnósticos](Exportando-Diagnosticos)).

**Um usuário consegue burlar?**
Um usuário comum, não. Um administrador local pode parar o serviço ou alterar o registro: o produto não é inviolável para administradores, mas as Correções e a conformidade personalizada mostram isso ([Modelo de segurança](Modelo-de-Seguranca)).

**Como relato um erro ou uma vulnerabilidade?**
Erros como [issue](https://github.com/sesantanajr/Intune-RebootManager/issues); vulnerabilidades em particular, pelo [GitHub Security Advisories](https://github.com/sesantanajr/Intune-RebootManager/security/policy).
