<p align="center">
  <img src="assets/branding/hero-banner.png" alt="Intune Reboot Manager: gerenciamento corporativo de reinicialização do Windows com Microsoft Intune e Group Policy" width="100%">
</p>

<p align="center">
  <a href="README.md">English</a> · <b>Português (Brasil)</b>
</p>

<p align="center">
  <a href="https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml/badge.svg"></a>
  <a href="LICENSE"><img alt="Licença: MIT" src="https://img.shields.io/badge/license-MIT-blue.svg"></a>
  <a href="https://github.com/sesantanajr/Intune-RebootManager/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/sesantanajr/Intune-RebootManager"></a>
  <a href="https://github.com/sesantanajr/Intune-RebootManager/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/sesantanajr/Intune-RebootManager/total"></a>
</p>

# Intune Reboot Manager

Solução corporativa de gerenciamento de reinicialização do Windows com adiamento progressivo, notificações personalizáveis,
identidade visual corporativa, reinicialização obrigatória e políticas ADMX/ADML centralizadas para Microsoft Intune e
Group Policy.

Computadores que nunca reiniciam acumulam atualizações pendentes, drivers não aplicados e vazamentos de memória. O Reboot Manager
avisa o usuário quando o computador precisa reiniciar, permite adiar dentro dos limites que você define e, **somente se você
habilitar**, reinicia o dispositivo no prazo final depois de uma contagem regressiva visível.

## Destaques

* **Ciclo claro**: o tempo é medido desde o último boot válido com relógio monotônico; suspensão, hibernação, logoff e troca de
  usuário nunca zeram o ciclo. Desligamentos com Inicialização Rápida (Fast Startup) são tratados explicitamente e o recurso
  nunca é desativado.
* **Adiamento progressivo**: 8 h, 4 h, 2 h, 1 h e 30 min por padrão; estratégias fixa, só prazo, sem adiamento e auditoria.
  Adiamentos nunca ultrapassam o prazo final.
* **Seguro por padrão**: uma instalação nova apenas audita. Reinicialização automática exige três configurações explícitas
  (Enforce, MandatoryRestart e auditoria desligada). Política inválida nunca reinicia o dispositivo.
* **Respeitoso**: apresentações, tela cheia, reuniões (heurística), RDP, bateria, aplicativos críticos e sessão bloqueada podem
  segurar a contagem dentro de um limite configurável; janela de manutenção, horário ativo e fim de semana são respeitados.
* **Sua marca**: nomes da empresa e do aplicativo, cores, logotipo, banner, ícone, mensagens com 15 variáveis e links de suporte.
  Inglês e português do Brasil incluídos.
* **Experiência nativa**: notificações do Windows e uma janela acessível (teclado, leitores de tela, alto contraste, tema claro e
  escuro, DPI por monitor, vários monitores) com ícone na área de notificação. Fechar a janela nunca concede adiamento.
* **Gestão centralizada**: 101 políticas ADMX (ADML en-US e pt-BR), scripts de app Win32 do Intune, Remediations e Custom
  Compliance.
* **Observável**: logs CMTrace na pasta do Intune Management Extension, Log de Eventos de Aplicativo, status local para relatórios
  e diagnóstico anonimizado.

## Como funciona

```mermaid
flowchart LR
  A[Último boot válido] --> B[Monitoramento]
  B -->|limite de aviso, 120 h| C[Lembretes e adiamentos]
  C -->|prazo menos contagem, ou adiamentos esgotados| D[Contagem final, 15 min]
  D -->|só com reinicialização automática habilitada| E[Reinicialização]
  E --> A
```

Um serviço LocalSystem avalia a política e guarda o estado do ciclo. Em cada sessão conectada ele inicia um pequeno agente com o
token do próprio usuário para mostrar notificações e a janela de lembrete. O agente conversa com o serviço por um pipe nomeado
protegido; todas as decisões ficam no serviço. Veja [docs/pt-BR/ARQUITETURA.md](docs/pt-BR/ARQUITETURA.md).

## Interface

As imagens abaixo são geradas pelo próprio aplicativo em modo de pré-visualização com dados de exemplo
(`RebootManager.UI.exe --preview <estágio> --lang pt-BR --screenshot <arquivo>`), renderizadas pelo CI em Windows. Não são
mockups, e o modo de pré-visualização não reinicia nada.

| Lembrete (aviso) | Contagem final |
|---|---|
| ![Janela de lembrete, estágio de aviso, tema claro, dados de exemplo](docs/images/ui/pt-BR-Warning-light.png) | ![Janela de lembrete, contagem final, tema escuro, dados de exemplo](docs/images/ui/pt-BR-FinalCountdown-dark.png) |

## Requisitos

* Windows 10 22H2 ou Windows 11, x64 (há build ARM64, ainda não testada em hardware ARM64).
* Microsoft Intune (app Win32, importação de ADMX, Remediations e Custom Compliance opcionais) ou Group Policy do Active Directory.
* Nada mais a instalar: os binários são self-contained (.NET 10 LTS).
* Remediations exigem licença Windows Enterprise E3/E5, Education A3/A5 ou Windows VDA (requisito da Microsoft).

## Início rápido (Intune)

**Guia passo a passo com capturas do portal: [docs/pt-BR/GUIA-DE-IMPLANTACAO.md](docs/pt-BR/GUIA-DE-IMPLANTACAO.md)**

<p align="center"><img src="docs/images/intune/10-profile-review.png" width="780" alt="Perfil de configuração do Intune criado a partir do ADMX importado (valores Balanced)"></p>

1. **Baixe** a [versão mais recente](https://github.com/sesantanajr/Intune-RebootManager/releases/latest): um `.intunewin`
   (`x64-Intel-AMD` para quase todos os PCs, `ARM64` para dispositivos Arm) e o `Intune-files.zip` com o ADMX/ADML e os
   scripts do Intune (ou compile a partir do código, veja a wiki).
2. **Políticas**: em *Dispositivos > Configuração > Importar ADMX*, envie `ADMX\Intune-RebootManager.admx` com
   `ADMX\en-US\Intune-RebootManager.adml` do zip e crie um perfil a partir do modelo importado. O Intune aceita apenas o ADML en-US;
   o ADML pt-BR é para Group Policy.
3. **Aplicativo**: adicione um app Win32 com o `.intunewin`. Comando de instalação
   `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1`, desinstalação
   `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1`, comportamento *Sistema*, script de detecção
   `Win32-app\Detect.ps1` do zip (executar como processo de 64 bits).
4. **Comece em auditoria**, revise os logs, depois mova um grupo piloto para *NotificationOnly* e, mais tarde, para *Balanced*.
5. Opcional: Remediations (`Detect-`/`Remediate-RebootManagerHealth`, `Detect-`/`Remediate-RebootCompliance`) e Custom Compliance
   (`Discovery-RebootCompliance.ps1` com `RebootCompliance.json`).

> **Ainda não testado** ([VALIDATION.md](VALIDATION.md)): os lembretes e a janela em uma sessão real de usuário no Windows
> 10/11, uma reinicialização automática real, a instalação pelo Intune em um dispositivo e hardware ARM64. Comece com um grupo
> piloto em modo de auditoria.

Group Policy: copie o ADMX e as duas pastas de ADML para o Central Store. Guias passo a passo na
[wiki](https://github.com/sesantanajr/Intune-RebootManager/wiki/Inicio).

## Perfis de referência

| Perfil | Modo | Primeiro lembrete | Prazo final | Adiamentos |
|---|---|---|---|---|
| Audit | Somente auditoria | 120 h | 168 h | apenas registrados |
| NotificationOnly | Lembretes, nunca reinicia sozinho | 120 h | 168 h | 5 |
| Relaxed | Reinicialização automática | 240 h | 336 h | 6 |
| Balanced | Reinicialização automática | 120 h | 168 h | 5 |
| Strict | Reinicialização automática | 96 h | 120 h | 4 |
| Critical | Reinicialização automática | 48 h | 72 h | 3 |
| SharedDevices | Reinicialização automática na janela 22:00-05:00, aguarda enquanto houver vários usuários | 120 h | 168 h | 3 |

Os perfis estão em [examples/Policies](examples/Policies) (documentação, não são arquivos de importação do Intune) e
[examples/Registry](examples/Registry) (somente laboratório). Teste um sem tocar em nenhum dispositivo:
`RebootManager.Diagnostics.exe simulate --profile Balanced --user AlwaysSnooze`.

## Documentação

| Documento | Conteúdo |
|---|---|
| [Referência de políticas](docs/pt-BR/POLICY-REFERENCE.md) | Todas as políticas, valores de registro, padrões, faixas e dependências |
| [Rastreabilidade](docs/TRACEABILITY.md) | ADMX, ADML, registro, código, testes e documentação de cada valor |
| [Arquitetura](docs/pt-BR/ARQUITETURA.md) | Componentes, máquina de estados, validação de boot, IPC e reinicialização |
| [Segurança](SECURITY.md) | Modelo de ameaças e o que o produto nunca faz |
| [Limitações conhecidas](KNOWN_LIMITATIONS.md) | Inclui o limite de ADML só en-US da importação do Intune |
| [Validação](VALIDATION.md) | O que foi testado, como, e o que não foi |
| [Referências](docs/REFERENCES.md) | Documentação Microsoft usada em cada decisão |
| [Guia de implantação](docs/pt-BR/GUIA-DE-IMPLANTACAO.md) | Intune passo a passo, com capturas de tela |
| [Wiki](https://github.com/sesantanajr/Intune-RebootManager/wiki/Inicio) | Implantação, operação, solução de problemas e perguntas frequentes |

## Segurança

O Reboot Manager não cria exclusões no Defender, não altera UAC nem a política de execução, não baixa nem executa código, não
armazena credenciais e não envia telemetria. Nunca desativa o Fast Startup nem o Windows Update e nunca cancela reinicializações do
Windows Update, Intune ou Configuration Manager. Não é inviolável para administradores locais. Relate vulnerabilidades de forma
privada conforme o [SECURITY.md](SECURITY.md).

## Contribuindo

Veja [CONTRIBUTING.md](CONTRIBUTING.md). Nunca teste reinicializações em um computador real: use o simulador ou uma VM descartável.

## Licença e comunidade

[MIT](LICENSE). Criado por Sérgio Sant'Ana Júnior para a comunidade [Jornada 365](https://jornada365.cloud).
Microsoft, Windows e Intune são marcas do grupo Microsoft; este projeto não é afiliado à Microsoft.
