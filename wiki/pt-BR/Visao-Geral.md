# Visão geral

English: [Overview](Overview)

Computadores que nunca são reiniciados acumulam atualizações pendentes, drivers antigos e vazamentos de memória. O Reboot Manager avisa as pessoas quando o computador precisa reiniciar, permite adiar dentro dos seus limites e, **só se você habilitar**, reinicia o computador em um prazo, depois de uma contagem visível.

| Lembrete | Contagem final |
|---|---|
| ![Lembrete com os botões Adiar, Agendar e Reiniciar agora](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Warning-light.png) | ![Contagem final antes da reinicialização, tema escuro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-FinalCountdown-dark.png) |

*Imagens do próprio aplicativo, com dados de exemplo.*

## Como funciona

```mermaid
flowchart LR
  A[Última reinicialização] --> B[Observar]
  B -->|após 120 h| C[Lembretes e adiamentos]
  C -->|"só se você habilitou reinicializações: 15 min antes de 168 h, ou depois do último adiamento"| D[Contagem, 15 min]
  D --> E[Reinicialização]
  E --> A
```

Os números são os padrões, e todos podem ser mudados. A história completa: [Como funciona o ciclo](Como-Funciona-o-Ciclo).

## O que ele faz

* **Mede o tempo desde a última reinicialização de verdade.** Suspender, hibernar, sair da conta e desligar com a Inicialização Rápida não zeram a contagem, e mudar o relógio não muda nada ([Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)).
* **Lembra de forma progressiva.** Notificação, janela e ícone na bandeja. Os adiamentos ficam cada vez menores: 8 h, 4 h, 2 h, 1 h, 30 min ([Estratégias de adiamento](Estrategias-de-Adiamento), [Notificações](Notificacoes)).
* **Cumpre um prazo, se você pedir** ([Prazos e contagem final](Prazos-e-Contagem-Final), [Modos de reinicialização](Modos-de-Reinicializacao)).
* **Respeita a situação.** Apresentações, tela cheia, reuniões, sessões remotas, bateria e aplicativos críticos podem segurar a reinicialização dentro de um limite; janelas de manutenção, horário ativo e fim de semana a levam para um horário permitido. No prazo absoluto a reinicialização vem de qualquer forma, a menos que você decida diferente ([Exceções e adiamentos automáticos](Excecoes), [Janelas de manutenção](Janelas-de-Manutencao)).
* **Tem a cara da sua organização.** Nomes, cores, logotipo, banner, ícone e textos são seus para mudar ([Identidade visual](Identidade-Visual)).
* **Presta contas.** Logs, eventos, um status que o Intune consegue ler e uma ferramenta que explica em palavras o que vai acontecer e por quê ([Status e relatórios](Status-e-Relatorios), [CLI de diagnóstico](CLI-de-Diagnostico)).

## O que ele nunca faz

* Reiniciar um computador sem as três configurações abaixo, ou por causa de uma política inválida.
* Cancelar uma reinicialização do Windows Update, do Intune ou do Configuration Manager. Ela conta como reinicialização.
* Desativar a Inicialização Rápida ou o Windows Update, alterar o Microsoft Defender, o UAC ou a política de execução.
* Baixar ou executar código, guardar senhas ou enviar telemetria.
* Se esconder de administradores: um administrador local pode parar o serviço ou alterar seus valores. As Correções e a conformidade personalizada mostram isso ([Modelo de segurança](Modelo-de-Seguranca)).

## Três modos

| Modo | O que os usuários veem | Reinicia? | Como obter |
|---|---|---|---|
| Observar | Nada | Nunca | Padrão (`AuditMode = 1`) |
| Lembrar | Lembretes e adiamentos, sem contagem | Só quando o usuário escolhe | `AuditMode = 0`, `ManagementMode = 1` |
| Reiniciar | Lembretes, adiamentos, contagem | Sim, depois da contagem | `AuditMode = 0`, `ManagementMode = 2` **e** `MandatoryRestart = 1` |

Sem `AuditMode = 0` nada é mostrado; se faltar uma das outras duas, o produto só lembra. O `status` diz qual falta ([Modos de reinicialização](Modos-de-Reinicializacao)).

## As partes

| Parte | Tarefa |
|---|---|
| `RebootManager.Service.exe` | Serviço do Windows (LocalSystem). Lê a política, conduz o ciclo, inicia o agente nas sessões, reinicia o computador |
| `RebootManager.UI.exe` | Agente na sessão do usuário, nunca elevado. Mostra os lembretes; todas as decisões ficam com o serviço |
| `RebootManager.Diagnostics.exe` | Ferramenta de linha de comando: status, conferência da política, simulação, pré-visualização. Não consegue reiniciar nada |
| Scripts PowerShell | Instalação, reparo, remoção, suporte, detecção do Intune, Correções e conformidade personalizada |
| ADMX e ADML | 102 políticas para Intune e Política de Grupo, em inglês e português |

Como trabalham juntas: [Arquitetura](Arquitetura).

## Próximos passos

1. [Baixar](Baixar) e [requisitos](Requisitos)
2. [Implantação no Intune passo a passo](Implantacao-no-Intune-Passo-a-Passo) ou [Implantação via Política de Grupo](Implantacao-via-Group-Policy)
3. [Perfis de referência](Perfis-de-Referencia) e [estratégia de implantação](Estrategia-de-Implantacao)
4. [Limitações conhecidas](Limitacoes-Conhecidas), antes de começar com reinicializações automáticas
