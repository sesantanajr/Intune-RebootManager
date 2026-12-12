[English](Home) · **Português (Brasil)**

# Intune Reboot Manager

English: [Home](Home)

O Intune Reboot Manager é uma solução de gerenciamento de reinicialização do Windows para administradores de Microsoft Intune e Group Policy. Um serviço C# (LocalSystem) mede o tempo desde o último boot válido, um agente WPF avisa o usuário dentro de limites que você define, e scripts PowerShell 5.1 e modelos administrativos ADMX/ADML cuidam da implantação, da conformidade e do diagnóstico. Esta wiki descreve como a solução funciona, como implantá-la e como operá-la.

> **Seguro por padrão.** Uma instalação nova apenas audita: calcula prazos e grava logs, mas não mostra notificações e não reinicia nada. Reinicialização automática exige três configurações explícitas: `ManagementMode = Enforce`, `MandatoryRestart = 1` e `AuditMode = 0`. Política inválida nunca reinicia o dispositivo.

## Em resumo

| Tema | O que o produto faz |
|---|---|
| Ciclo | Mede o tempo desde o último boot válido com relógio monotônico. Suspensão, hibernação, logoff e troca de usuário não zeram o ciclo. |
| Adiamento | Progressivo (8 h, 4 h, 2 h, 1 h e 30 min por padrão), fixo, só prazo, sem adiamento ou somente auditoria. Nenhum adiamento ultrapassa o prazo final. |
| Reinicialização | Só com a trava de três chaves. Contagem final visível antes de reiniciar; o serviço relê a política imediatamente antes de agir. |
| Respeito ao usuário | Apresentações, tela cheia, reuniões (heurística), RDP, bateria, aplicativos críticos, sessão bloqueada, janela de manutenção, horário ativo e fim de semana. |
| Identidade visual | Nome da empresa e do aplicativo, cores, logotipo, banner, ícone, mensagens com 15 variáveis e links de suporte. |
| Gestão | 101 políticas ADMX (114 valores de registro), ADML en-US e pt-BR, app Win32, Remediations e Custom Compliance. |
| Observabilidade | Logs CMTrace, Log de Eventos de Aplicativo, status local no registro e diagnóstico anonimizado. Sem telemetria. |

O produto nunca desativa o Fast Startup, nunca cancela reinicializações do Windows Update, do Intune ou do Configuration Manager e não é inviolável para administradores locais. Detalhes em [Modelo de segurança](Modelo-de-Seguranca) e [Limitações conhecidas](Limitacoes-Conhecidas).

## Por onde começar

1. Leia a [Visão geral](Visao-Geral) e os [Requisitos](Requisitos).
2. Entenda o [ciclo de reinicialização](Como-Funciona-o-Ciclo) e os [modos de reinicialização](Modos-de-Reinicializacao).
3. Siga a **[Implantação no Intune passo a passo](Implantacao-no-Intune-Passo-a-Passo)**, com capturas de tela: baixe a [versão mais recente](https://github.com/sesantanajr/Intune-RebootManager/releases/latest), importe as políticas e publique o app Win32.
4. Sem Intune, use [Group Policy](Implantacao-via-Group-Policy). Para gerar o pacote você mesmo, veja [Compilando o código](Compilando-o-Codigo).
5. Siga a [estratégia de implantação](Estrategia-de-Implantacao): auditoria, piloto em NotificationOnly e, depois, imposição.

## Índice por assunto

### Conceitos

| Página | Conteúdo |
|---|---|
| [Visão geral](Visao-Geral) | O que é, o que faz e o que nunca faz |
| [Requisitos](Requisitos) | Windows, licenças, Intune e Group Policy |
| [Arquitetura](Arquitetura) | Serviço, agente, pipe nomeado, estado e política |
| [Como funciona o ciclo](Como-Funciona-o-Ciclo) | Máquina de estados do boot até a reinicialização |
| [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup) | Quais boots reiniciam o ciclo |
| [Estratégias de adiamento](Estrategias-de-Adiamento) | Progressivo, fixo, só prazo, sem adiamento e auditoria |
| [Prazos e contagem final](Prazos-e-Contagem-Final) | Como o prazo é calculado e protegido |
| [Modos de reinicialização](Modos-de-Reinicializacao) | Auditoria, somente notificar, Graceful, Mandatory e Force |
| [Exceções e adiamentos automáticos](Excecoes) | Apresentação, reunião, bateria, RDP e outras |
| [Janelas de manutenção](Janelas-de-Manutencao) | Janela, horário ativo e fim de semana |
| [Integração com o Windows Update](Integracao-com-Windows-Update) | Reinicialização pendente e coordenação |

### Experiência do usuário

| Página | Conteúdo |
|---|---|
| [Notificações](Notificacoes) | Toast, janela de lembrete e ícone na área de notificação |
| [Identidade visual](Identidade-Visual) | Logotipo, banner, cores e tema |
| [Variáveis de mensagem](Variaveis-de-Mensagem) | As 15 variáveis e as regras de texto |
| [Acessibilidade](Acessibilidade) | Teclado, leitores de tela, alto contraste e DPI |

### Implantação

| Página | Conteúdo |
|---|---|
| [Compilando o código](Compilando-o-Codigo) | Build, pacote e `.intunewin` |
| [Implantação no Intune passo a passo](Implantacao-no-Intune-Passo-a-Passo) | Guia com capturas de tela do portal |
| [Intune: app Win32](Intune-App-Win32) | Instalação, desinstalação e detecção |
| [Intune: importação de ADMX](Intune-Importacao-ADMX) | Limites da importação e perfil de configuração |
| [Implantação via Group Policy](Implantacao-via-Group-Policy) | Central Store e ADML pt-BR |
| [Intune: Remediations (Correções)](Intune-Correcoes) | Saúde do serviço e conformidade de reinicialização |
| [Intune: Custom Compliance](Intune-Conformidade-Personalizada) | Script de descoberta e arquivo de regras |
| [Perfis de referência](Perfis-de-Referencia) | Audit, NotificationOnly, Relaxed, Balanced, Strict, Critical e SharedDevices |
| [Estratégia de implantação](Estrategia-de-Implantacao) | Piloto, ondas e reversão |

### Referência

| Página | Conteúdo |
|---|---|
| [Referência de políticas](Referencia-de-Politicas) | As 101 políticas por categoria |
| [Referência do registro](Referencia-do-Registro) | Chaves de política, produto e status |
| [Referência dos scripts](Referencia-dos-Scripts) | Parâmetros e códigos de saída |
| [CLI de diagnóstico](CLI-de-Diagnostico) | `RebootManager.Diagnostics.exe` |
| [IDs de evento](IDs-de-Evento) | Todos os eventos 1000 a 2200 |

### Operação

| Página | Conteúdo |
|---|---|
| [Registros de log](Registros-de-Log) | Arquivos, formato, rotação e Log de Eventos |
| [Status e relatórios](Status-e-Relatorios) | Chave Status e uso em Intune |
| [Exportando diagnósticos](Exportando-Diagnosticos) | ZIP anonimizado |
| [Solução de problemas](Solucao-de-Problemas) | Sintomas, causas e verificações |
| [Atualização e desinstalação](Atualizacao-e-Desinstalacao) | O que é preservado e o que é removido |
| [Dispositivos compartilhados](Dispositivos-Compartilhados) | Vários usuários no mesmo computador |
| [Testes e simulação](Testes-e-Simulacao) | Simulador, testes automatizados e limites da validação |

### Segurança e dúvidas

| Página | Conteúdo |
|---|---|
| [Modelo de segurança](Modelo-de-Seguranca) | Ameaças, controles e o que o produto nunca faz |
| [Privacidade](Privacidade) | Dados lidos, gravados e nunca enviados |
| [Perguntas frequentes](Perguntas-Frequentes) | Respostas curtas |
| [Limitações conhecidas](Limitacoes-Conhecidas) | O que o produto não faz ou não garante |

## Links do repositório

* [README em português](https://github.com/sesantanajr/Intune-RebootManager/blob/main/README.pt-BR.md)
* [Referência completa e gerada das políticas (pt-BR)](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/POLICY-REFERENCE.md)
* [Arquitetura (pt-BR)](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/ARQUITETURA.md)
* [SECURITY.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/SECURITY.md) · [KNOWN_LIMITATIONS.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/KNOWN_LIMITATIONS.md) · [CHANGELOG.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md)

Projeto de código aberto sob licença MIT, criado por Sérgio Sant'Ana Júnior para a comunidade [Jornada 365](https://jornada365.cloud). Microsoft, Windows e Intune são marcas do grupo Microsoft; este projeto não é afiliado à Microsoft.
