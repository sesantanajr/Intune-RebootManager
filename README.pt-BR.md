<p align="center">
  <img src="assets/branding/hero-banner.png" alt="Intune Reboot Manager: gerenciamento corporativo de reinicialização do Windows com Microsoft Intune e Group Policy" width="100%">
</p>

<p align="center">
  <a href="README.md">English</a> · <b>Português (Brasil)</b>
</p>

<p align="center">
  <a href="https://github.com/sesantanajr/Intune-RebootManager/releases/latest"><img alt="Versão" src="https://img.shields.io/github/v/release/sesantanajr/Intune-RebootManager?label=vers%C3%A3o"></a>
  <a href="https://github.com/sesantanajr/Intune-RebootManager/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/sesantanajr/Intune-RebootManager/total"></a>
  <a href="https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml/badge.svg"></a>
  <img alt="Windows 10 1809 ou posterior e Windows 11, x64 e ARM64" src="https://img.shields.io/badge/Windows-10%201809%2B%20%7C%2011%20%7C%20x64%20%7C%20ARM64-0078D4">
  <a href="LICENSE"><img alt="Licença: MIT" src="https://img.shields.io/badge/licen%C3%A7a-MIT-blue.svg"></a>
</p>

# Intune Reboot Manager

Computadores que nunca são reiniciados acumulam atualizações pendentes, drivers antigos e vazamentos de memória. O Reboot Manager
avisa quando o computador precisa reiniciar, deixa a pessoa adiar dentro dos limites que você define e, somente se você habilitar,
reinicia o computador no prazo final, depois de uma contagem regressiva visível. Tudo é gerenciado pelo Microsoft Intune ou por
Group Policy.

## Download

**Versão 2.0.0** · [todas as versões](https://github.com/sesantanajr/Intune-RebootManager/releases) · [novidades](https://github.com/sesantanajr/Intune-RebootManager/wiki/Novidades) · [changelog](CHANGELOG.md) (em inglês)

| Arquivo | O que é |
|---|---|
| **[Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin)** | O aplicativo para o Intune (Win32). Um só arquivo para x64 e ARM64 |
| **[Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip)** | Modelos ADMX/ADML, script de detecção, conformidade personalizada e correções (Remediations) |
| [Intune-RebootManager-2.0.0-Package.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Package.zip) | O mesmo aplicativo em arquivos comuns: Configuration Manager, Group Policy, instalação manual |
| [SHA256SUMS.txt](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/SHA256SUMS.txt) | Somas de verificação ([como conferir](#conferir-o-download)) |

Para o Intune você precisa dos dois primeiros. Em seguida: o **[guia de implantação passo a passo](docs/pt-BR/GUIA-DE-IMPLANTACAO.md)**
ou o [início rápido](#início-rápido-com-o-intune) abaixo.

## O que as pessoas veem

| Lembrete | Contagem final |
|---|---|
| ![Lembrete com os botões Adiar, Agendar e Reiniciar agora](docs/images/ui/pt-BR-Warning-light.png) | ![Contagem final antes da reinicialização, tema escuro](docs/images/ui/pt-BR-FinalCountdown-dark.png) |

As imagens são do próprio aplicativo, com dados de exemplo. Cores, logotipo, nomes e textos podem ser os da sua empresa. Inglês e
português do Brasil já vêm incluídos.

## Destaques

* **Regras claras.** O tempo conta desde a última reinicialização de verdade. Suspender, hibernar, sair da conta e desligar com a
  Inicialização Rápida não zeram a contagem, e mudar o relógio não muda o prazo.
* **Lembretes com resposta.** Notificação, janela e ícone na bandeja: adiar, escolher um horário ou reiniciar agora. Os adiamentos
  ficam cada vez menores (8 h, 4 h, 2 h, 1 h e 30 min por padrão) e nunca passam do prazo.
* **Seguro por padrão.** Uma instalação nova só observa. A reinicialização automática exige
  [três configurações explícitas](#seguro-por-padrão).
* **Respeitoso.** Apresentações, tela cheia, reuniões, sessões remotas, bateria e aplicativos críticos podem segurar a contagem
  dentro de um limite. Há janela de manutenção, horário ativo e fim de semana. Os aplicativos podem perguntar sobre trabalho não
  salvo, a menos que você escolha forçar o fechamento.
* **Leve.** 2 MB, sobre o .NET Framework que faz parte do Windows. Nenhum runtime para instalar ou atualizar.
* **Instalador preciso.** Verifica antes o computador e cada arquivo, troca os arquivos, espera o serviço responder e devolve a versão
  anterior quando algo falha.
* **Gestão centralizada.** 102 políticas (ADMX com ADML em inglês e português), detecção, correções e conformidade personalizada.
* **Observável.** Logs CMTrace junto dos logs do Intune, Log de Eventos de Aplicativo, status ao vivo e diagnóstico anonimizado. Sem
  telemetria.

## Início rápido com o Intune

1. **Modelos.** Em *Dispositivos > Configuração > Importar ADMX*, importe `ADMX\Intune-RebootManager.admx` com
   `ADMX\en-US\Intune-RebootManager.adml` do *Intune-files* e espere o status *Disponível*. O Intune aceita somente o ADML en-US; o
   pt-BR é para Group Policy.
2. **Política.** Crie um perfil a partir de *Modelos administrativos importados*. Sem política o produto só observa, então este
   passo pode ficar para depois.
3. **Aplicativo.** Adicione um *Aplicativo do Windows (Win32)* com o `.intunewin`:

   | Configuração | Valor |
   |---|---|
   | Comando de instalação | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1` |
   | Comando de desinstalação | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1` |
   | Comportamento de instalação | Sistema |
   | Arquitetura do sistema operacional | x64 e ARM64 |
   | Sistema operacional mínimo | Windows 10 1809 |
   | Regra de detecção | Script personalizado: `Win32-app\Detect.ps1` do *Intune-files* |

4. **Piloto.** Atribua a um grupo pequeno, confira os logs, depois passe para *NotificationOnly* e, mais tarde, para *Balanced*
   ([perfis de referência](#perfis-de-referência)).
5. **Opcional.** Correções (Remediations) e conformidade personalizada, também no *Intune-files*.

O [guia de implantação](docs/pt-BR/GUIA-DE-IMPLANTACAO.md) mostra cada tela. Para **Group Policy**, copie o ADMX e as duas pastas de
ADML para o Central Store e instale o *Package* ([wiki](https://github.com/sesantanajr/Intune-RebootManager/wiki/Implantacao-via-Group-Policy)).

**Experimente sem tocar em nenhum computador:** `RebootManager.Diagnostics.exe simulate --profile Balanced --user AlwaysSnooze`
mostra o ciclo inteiro, e `preview --stage Warning` abre a janela com dados de exemplo. Nenhum dos dois consegue reiniciar nada.

## Seguro por padrão

A reinicialização automática só acontece quando as três configurações permitem. Os padrões nunca reiniciam um computador.

| Configuração | Padrão | Necessário para reiniciar automaticamente |
|---|---|---|
| `AuditMode` | 1 (só observa) | 0 |
| `ManagementMode` | 1 (só notifica) | 2 (impõe) |
| `MandatoryRestart` | 0 | 1 |

Uma política inválida também nunca reinicia: a última válida continua valendo para os lembretes, e as reinicializações automáticas
param até a correção. A sétima reinicialização automática em um dia, ou a terceira seguida logo após ligar, também não acontece: o
produto então espera 24 horas.

## Como funciona

```mermaid
flowchart LR
  A[Última reinicialização válida] --> B[Monitoramento]
  B -->|limite de aviso, 120 h| C[Lembretes e adiamentos]
  C -->|"só se você habilitou reinicializações: 15 min antes do prazo, ou depois do último adiamento"| D[Contagem final, 15 min]
  D --> E[Reinicialização]
  E --> A
```

Um serviço do Windows avalia a política e toma todas as decisões. Em cada sessão ele inicia um pequeno agente, com os direitos do
próprio usuário, que mostra os lembretes e repassa as respostas por um pipe nomeado protegido. Mais em
[docs/pt-BR/ARQUITETURA.md](docs/pt-BR/ARQUITETURA.md).

## Perfis de referência

| Perfil | Modo | Primeiro lembrete | Prazo final | Adiamentos |
|---|---|---|---|---|
| Audit | Só observa, não mostra nada | 120 h (só no log) | 168 h (só no log) | nenhum |
| NotificationOnly | Lembretes, nunca reinicia sozinho | 120 h | 168 h | 5 |
| Relaxed | Reinicialização automática | 240 h | 336 h | 6 |
| Balanced | Reinicialização automática | 120 h | 168 h | 5 |
| Strict | Reinicialização automática | 96 h | 120 h | 4 |
| Critical | Reinicialização automática | 48 h | 72 h | 3 |
| SharedDevices | Reinicialização automática das 22:00 às 05:00, espera até 2 horas enquanto houver vários usuários conectados | 120 h | 168 h | 3 |

Os valores estão em [examples/Policies](examples/Policies) (para leitura, não são arquivos de importação do Intune) e em
[examples/Registry](examples/Registry) (para laboratório).

## Requisitos

| | |
|---|---|
| Windows | Windows 10 versão 1809 ou posterior e Windows 11 em x64; Windows 11 em ARM64 |
| .NET | .NET Framework 4.7.2 ou posterior, que já faz parte dessas versões do Windows |
| Intune | Apps Win32 e importação de ADMX. Remediations exigem Windows Enterprise E3/E5, Education A3/A5 ou VDA (requisito da Microsoft) |
| Sem Intune | Group Policy, ou qualquer ferramenta que execute o `Install.ps1` como administrador |

O que foi testado em cada sistema, e o que não foi, está em [VALIDATION.md](VALIDATION.md). Comece com um grupo piloto.

## Atualizar da versão 1.0

* **Aplicativo.** Adicione a 2.0.0 como um novo app Win32 que substitui a 1.0.0, com *Desinstalar versão anterior* em **Não**. Ela
  troca a versão antiga no lugar. O ciclo, os adiamentos já usados, os logs e a política são mantidos. Só onde a versão 1.0 tentou
  reiniciar sem sucesso os lembretes recomeçam, com o aviso mínimo inteiro (4 horas por padrão).
* **Políticas.** A versão 2.0 lê todos os valores da 1.0; nada precisa mudar. Os modelos novos têm namespace próprio, então podem ser
  importados ao lado dos antigos quando você quiser a configuração nova.

A versão 1.0 não conseguia reiniciar um computador com usuário conectado, a menos que os aplicativos fossem fechados à força: o
Windows recusava o pedido (erro 1191). Leia as [novidades](https://github.com/sesantanajr/Intune-RebootManager/wiki/Novidades#leia-antes-de-atualizar)
antes de atualizar computadores com reinicialização automática, porque agora ela acontece.

## Conferir o download

```powershell
Get-FileHash .\Intune-RebootManager-2.0.0.intunewin -Algorithm SHA256   # compare com o SHA256SUMS.txt
gh attestation verify .\Intune-RebootManager-2.0.0.intunewin --repo sesantanajr/Intune-RebootManager
```

O segundo comando usa a [GitHub CLI](https://cli.github.com) e prova que o arquivo foi gerado a partir deste repositório, pelo
workflow de publicação. Os programas não têm assinatura de código; você pode
[compilar e assinar por conta própria](https://github.com/sesantanajr/Intune-RebootManager/wiki/Compilando-o-Codigo).

## Documentação

| Documento | Conteúdo |
|---|---|
| [Guia de implantação](docs/pt-BR/GUIA-DE-IMPLANTACAO.md) | Intune passo a passo, com imagens do portal |
| [Wiki](https://github.com/sesantanajr/Intune-RebootManager/wiki/Inicio) | Implantação, operação, solução de problemas e perguntas frequentes |
| [Referência de políticas](docs/pt-BR/POLICY-REFERENCE.md) | Todas as políticas, valores de registro, padrões e faixas |
| [Arquitetura](docs/pt-BR/ARQUITETURA.md) e [decisões](docs/adr) | Componentes, ciclo, como a reinicialização é pedida, por que C# e não Rust |
| [Validação](VALIDATION.md) | O que foi testado, como, e o que não foi |
| [Limitações conhecidas](docs/pt-BR/LIMITACOES-CONHECIDAS.md) | O que o produto não consegue fazer |
| [Modelo de segurança](docs/pt-BR/MODELO-DE-SEGURANCA.md) | Quem pode o quê, ameaças, limites |
| [Rastreabilidade](docs/TRACEABILITY.md) e [referências](docs/REFERENCES.md) | Cada valor, do ADMX ao código; a documentação da Microsoft por trás de cada decisão |

## Segurança

O Reboot Manager não cria exclusões no Defender, não altera o UAC nem a política de execução, não baixa nem executa código, não
guarda credenciais e não envia telemetria. Nunca desativa a Inicialização Rápida nem o Windows Update e nunca cancela reinicializações
do Windows Update, do Intune ou do Configuration Manager. Não é inviolável para administradores locais. Relate vulnerabilidades de
forma privada, como descrito em [SECURITY.md](SECURITY.md).

## Contribuindo

Veja [CONTRIBUTING.md](CONTRIBUTING.md#contribuindo-pt-br). Nunca teste reinicializações em um computador de que você precisa: use o
simulador ou uma máquina virtual descartável.

## Licença e comunidade

[MIT](LICENSE). Criado por Sérgio Sant'Ana Júnior para a comunidade [Jornada 365](https://jornada365.cloud). Microsoft, Windows e
Intune são marcas do grupo de empresas Microsoft; este projeto não tem afiliação com a Microsoft.
