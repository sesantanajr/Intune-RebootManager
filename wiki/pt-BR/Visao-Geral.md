# Visão geral

English: [Overview](Overview)

Esta página resume o que o Intune Reboot Manager faz, como as partes se encaixam e quais garantias de segurança o produto oferece. Os detalhes de cada tema estão nas páginas ligadas ao longo do texto.

## Por que gerenciar reinicializações

Computadores que nunca reiniciam acumulam atualizações pendentes, drivers não aplicados e vazamentos de memória. O Reboot Manager avisa o usuário quando o computador precisa reiniciar, permite adiar dentro dos limites definidos pelo administrador e, **somente se você habilitar**, reinicia o dispositivo no prazo final depois de uma contagem regressiva visível.

## Componentes

| Componente | Função |
|---|---|
| `RebootManager.Service.exe` | Serviço do Windows (LocalSystem, nome `J365RebootManager`). Lê políticas, avalia o ciclo, guarda o estado, inicia o agente em cada sessão, executa a reinicialização e publica o status. |
| `RebootManager.UI.exe` | Agente WPF que roda com o token do próprio usuário (nunca elevado). Mostra toasts, a janela de lembrete e o ícone na área de notificação. Todas as decisões ficam no serviço. |
| `RebootManager.Diagnostics.exe` | Ferramenta de linha de comando para status, validação de política, simulação e pré-visualização. Não consegue reiniciar o computador. Veja [CLI de diagnóstico](CLI-de-Diagnostico). |
| Scripts PowerShell 5.1 | Instalação, desinstalação, reparo, detecção, ferramentas, Remediations e Custom Compliance. Veja [Referência dos scripts](Referencia-dos-Scripts). |
| ADMX/ADML | 101 políticas de computador na chave `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`. Veja [Referência de políticas](Referencia-de-Politicas). |

A arquitetura completa está em [Arquitetura](Arquitetura).

## Como o ciclo funciona

```mermaid
flowchart LR
  A[Último boot válido] --> B[Monitoramento]
  B -->|limite de aviso, 120 h| C[Lembretes e adiamentos]
  C -->|prazo menos contagem, ou adiamentos esgotados| D[Contagem final, 15 min]
  D -->|só com reinicialização automática habilitada| E[Reinicialização]
  E --> A
```

Os valores 120 h e 15 min são os padrões de `WarningThresholdHours` e `FinalCountdownMinutes`. O prazo padrão (`MaximumUptimeHours`) é de 168 h. Veja [Como funciona o ciclo](Como-Funciona-o-Ciclo) e [Prazos e contagem final](Prazos-e-Contagem-Final).

## Garantias de segurança

| Garantia | Como é cumprida |
|---|---|
| O padrão só audita | `AuditMode = 1`, `ManagementMode = NotifyOnly (1)` e `MandatoryRestart = 0` por padrão. Sem política, o produto roda em auditoria: sem notificações e sem reinicializações. |
| Reinicialização automática exige três chaves | `ManagementMode = Enforce` **e** `MandatoryRestart = 1` **e** `AuditMode = 0`. Veja [Modos de reinicialização](Modos-de-Reinicializacao). |
| Política inválida não reinicia | O serviço mantém a última política válida para exibição, marca `PolicyValid = 0` e suspende a reinicialização automática até a correção. |
| Releitura antes de agir | O serviço relê a política imediatamente antes de reiniciar. Se ela não permitir mais, o pedido é cancelado. |
| Reinicializações de terceiros | Nunca cancela reinicializações do Windows Update, do Intune ou do Configuration Manager (`AbortSystemShutdown` nunca é chamado). |
| Fast Startup | Nunca é desativado. |
| Proteção contra loop | Seis reinicializações automáticas em 24 h, ou duas seguidas menos de 60 minutos após o boot, bloqueiam novas reinicializações automáticas por 24 h. |
| Administradores locais | O produto **não** é inviolável para administradores locais: eles podem parar o serviço ou alterar registro e arquivos. |
| Remediations | Os scripts de Remediations nunca reiniciam o computador. |

## Interface

As imagens abaixo são geradas pelo próprio aplicativo em modo de pré-visualização, renderizadas pelo CI em Windows. O modo de pré-visualização não reinicia nada.

| Normal (tema claro) | Contagem final (tema escuro) |
|---|---|
| ![Janela de lembrete, estágio Normal, tema claro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Normal-light.png) | ![Janela de lembrete, contagem final, tema escuro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-FinalCountdown-dark.png) |

*Modo de pré-visualização com dados de exemplo.*

Veja mais em [Notificações](Notificacoes), [Identidade visual](Identidade-Visual) e [Acessibilidade](Acessibilidade).

## Estado do projeto

O [CHANGELOG](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md) registra a versão 1.0.0, a primeira versão publicada (12/12/2026). O que foi e o que não foi testado está no [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md). O que foi e o que não foi validado está em [Testes e simulação](Testes-e-Simulacao); as restrições conhecidas, em [Limitações conhecidas](Limitacoes-Conhecidas).

## Próximos passos

* [Requisitos](Requisitos)
* [Estratégia de implantação](Estrategia-de-Implantacao)
* [Perfis de referência](Perfis-de-Referencia)
