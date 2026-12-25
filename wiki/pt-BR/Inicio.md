[English](Home) · **Português (Brasil)**

![Intune Reboot Manager: gestão de reinicializações do Windows com Microsoft Intune e Política de Grupo](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/assets/branding/hero-banner.png)

# Intune Reboot Manager

Lembra as pessoas de reiniciar o computador com Windows, permite adiar dentro dos seus limites e, só se você decidir, reinicia o computador depois de uma contagem visível. Para dispositivos gerenciados com Microsoft Intune ou Política de Grupo.

![Janela de lembrete com dados de exemplo](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Warning-light.png)

## Download

**Versão 2.0.0** · [novidades](Novidades) · [todas as versões](https://github.com/sesantanajr/Intune-RebootManager/releases)

| Arquivo | O que é |
|---|---|
| **[Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin)** | O aplicativo para o Intune (Win32). Um só arquivo para x64 e ARM64, 1 MB |
| **[Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip)** | Modelos ADMX/ADML, script de detecção, correções (Remediations) e conformidade personalizada |

Outros arquivos, conteúdo e como conferir: [Baixar](Baixar).

## Comece aqui

| Se você quer | Leia |
|---|---|
| **Implantar com o Intune** | [Implantação no Intune passo a passo](Implantacao-no-Intune-Passo-a-Passo), com capturas de tela |
| Implantar com Política de Grupo | [Implantação via Política de Grupo](Implantacao-via-Group-Policy) |
| Atualizar da versão 1.0 | [Novidades](Novidades) e depois [Atualização e desinstalação](Atualizacao-e-Desinstalacao) |
| Saber o que o produto faz e não faz | [Visão geral](Visao-Geral) |
| Conferir os requisitos | [Requisitos](Requisitos) |
| Escolher uma configuração | [Perfis de referência](Perfis-de-Referencia) e [Estratégia de implantação](Estrategia-de-Implantacao) |
| Consultar uma configuração | [Referência de políticas](Referencia-de-Politicas) |
| Resolver um problema | [Solução de problemas](Solucao-de-Problemas) e [Perguntas frequentes](Perguntas-Frequentes) |
| Experimentar sem mexer em um dispositivo | [Testes e simulação](Testes-e-Simulacao) |

## Seguro por padrão

* Uma instalação nova **só observa**: calcula prazos e grava logs, não mostra nada aos usuários e não reinicia nada.
* A reinicialização automática exige três configurações explícitas ao mesmo tempo: `ManagementMode = 2` (Enforce), `MandatoryRestart = 1` e `AuditMode = 0`.
* Uma política inválida nunca reinicia um computador.
* Os scripts do Intune nunca reiniciam um computador.
* O produto nunca cancela uma reinicialização do Windows Update, do Intune ou do Configuration Manager, e nunca desativa a Inicialização Rápida nem o Windows Update.
* Ele não é inviolável para administradores locais.

## Páginas por assunto

| Assunto | Páginas |
|---|---|
| Conceitos | [Arquitetura](Arquitetura), [Como funciona o ciclo](Como-Funciona-o-Ciclo), [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup), [Estratégias de adiamento](Estrategias-de-Adiamento), [Prazos e contagem final](Prazos-e-Contagem-Final), [Modos de reinicialização](Modos-de-Reinicializacao), [Exceções e adiamentos automáticos](Excecoes), [Janelas de manutenção](Janelas-de-Manutencao), [Integração com o Windows Update](Integracao-com-Windows-Update) |
| Implantação | [Intune: app Win32](Intune-App-Win32), [Intune: importação de ADMX](Intune-Importacao-ADMX), [Intune: Correções](Intune-Correcoes), [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada), [Atualização e desinstalação](Atualizacao-e-Desinstalacao) |
| Experiência do usuário | [Notificações](Notificacoes), [Identidade visual](Identidade-Visual), [Variáveis de mensagem](Variaveis-de-Mensagem), [Acessibilidade](Acessibilidade), [Dispositivos compartilhados](Dispositivos-Compartilhados) |
| Operação | [Referência dos scripts](Referencia-dos-Scripts), [CLI de diagnóstico](CLI-de-Diagnostico), [Registros de log](Registros-de-Log), [IDs de evento](IDs-de-Evento), [Status e relatórios](Status-e-Relatorios), [Exportando diagnósticos](Exportando-Diagnosticos), [Referência do registro](Referencia-do-Registro) |
| Segurança | [Modelo de segurança](Modelo-de-Seguranca), [Privacidade](Privacidade), [Limitações conhecidas](Limitacoes-Conhecidas) |
| Desenvolvimento | [Compilando o código](Compilando-o-Codigo), [Testes e simulação](Testes-e-Simulacao) |

## Em resumo

| Item | Valor |
|---|---|
| Serviço | `J365RebootManager` (*Jornada 365 Reboot Manager*), LocalSystem, início automático (atrasado) |
| Programas | `C:\Program Files\Jornada365\RebootManager` |
| Dados | `C:\ProgramData\Jornada365\RebootManager` (State, Cache, Assets, Logs, Diagnostics) |
| Chave de política | `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` |
| Chave de status | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` |
| Log de eventos | Aplicativo, origem `Jornada365-RebootManager`, IDs 1000 a 2200 |
| Arquivos de log | `J365-RebootManager-*.log`, formato CMTrace, junto dos logs do Intune |
| Políticas | 102 políticas, 115 valores de registro, ADML em inglês e português |
| Idiomas dos lembretes | Inglês (EUA) e português (Brasil) |

## Projeto

Código aberto sob a [licença MIT](https://github.com/sesantanajr/Intune-RebootManager/blob/main/LICENSE), criado por Sérgio Sant'Ana Júnior para a comunidade [Jornada 365](https://jornada365.cloud). Não é afiliado à Microsoft. [Repositório](https://github.com/sesantanajr/Intune-RebootManager/blob/main/README.pt-BR.md) · [Changelog](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md) · [O que foi testado](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md) · [Relatar um problema](https://github.com/sesantanajr/Intune-RebootManager/issues) · [Relatar uma vulnerabilidade](https://github.com/sesantanajr/Intune-RebootManager/security/policy)
