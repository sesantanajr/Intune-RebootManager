# Modelo de segurança

English: [Security Model](Security-Model)

O Reboot Manager executa um serviço como **LocalSystem** capaz de reiniciar o computador. O objetivo do projeto é que **ninguém além do dono da política (administrador do Intune ou do Group Policy) consiga fazer o produto reiniciar um dispositivo**, e que nenhum usuário consiga usá-lo para executar código ou ler dados que já não poderia ler. Esta página resume os ativos, as fronteiras de confiança, as ameaças consideradas e o que o produto nunca faz. Ela acompanha o arquivo [`SECURITY.md`](https://github.com/sesantanajr/Intune-RebootManager/blob/main/SECURITY.md) do repositório; em caso de divergência, vale o repositório. **O produto não é inviolável para administradores locais.**

## Garantias principais

| Garantia | Como é obtida |
|---|---|
| O padrão só audita | Sem política, `AuditMode = 1`, `ManagementMode = 1` e `MandatoryRestart = 0`: nada reinicia. |
| Três chaves para reiniciar | Reinicialização automática exige `ManagementMode = 2`, `MandatoryRestart = 1` e `AuditMode = 0`. Veja [Modos de reinicialização](Modos-de-Reinicializacao). |
| Política inválida nunca reinicia | Valores são tipados, validados e limitados por faixa; com política inválida, a reinicialização automática fica desligada. |
| Releitura antes de reiniciar | O serviço lê a política de novo logo antes de uma reinicialização automática e cancela o pedido se ela não permitir mais. |
| Sem loop de reinicialização | Seis reinicializações automáticas em 24 horas, ou duas seguidas em menos de 60 minutos após o boot, bloqueiam novas por 24 horas. |
| Não cancela outras ferramentas | Nunca cancela reinicializações do Windows Update, do Intune ou do Configuration Manager; `AbortSystemShutdown` não é chamado. |
| Nunca desativa o Fast Startup | O produto nunca altera Fast Startup, hibernação ou o Windows Update. |
| Correções do Intune nunca reiniciam | Os scripts de Remediations só detectam, restauram o serviço ou pedem uma reavaliação. |

## Ativos

* A capacidade de reiniciar o dispositivo (disponibilidade e possível perda de dados).
* O estado do ciclo e os logs (integridade do relatório de conformidade).
* Os privilégios LocalSystem do serviço.

## Fronteiras de confiança

| Fronteira | Controle |
|---|---|
| Fonte da política (`HKLM\SOFTWARE\Policies`) | Gravável apenas por administradores e SYSTEM. Os valores são tipados, limitados por faixa e validados. |
| Pipe nomeado (sessão do usuário para o serviço) | ACL (SYSTEM controle total; Administradores e Usuários autenticados leitura e gravação, sem criar instâncias; **rede negada**), `FirstPipeInstance`, mensagens de 64 KB, tempos limite de 10 s, conjunto fechado de comandos, validação no servidor, identidade do chamador obtida do handle do pipe, limite de taxa por processo e 64 conexões simultâneas. Veja [Arquitetura](Arquitetura). |
| Serviço para a sessão do usuário | O agente é iniciado com o **token do próprio usuário** (`WTSQueryUserToken` e `CreateProcessAsUser`), **nunca elevado**; o serviço nunca exibe interface. |
| Imagens de identidade visual | Local, UNC ou https; hosts permitidos; sem credenciais na URL; sem redirecionamento para fora da lista; limite de 2 MB e 4096 px; validação de cabeçalho PNG, JPEG ou ICO; SHA-256 opcional; cópia validada em um cache protegido; download remoto **desligado por padrão**. Veja [Identidade visual](Identidade-Visual). |
| Pasta de dados | `C:\ProgramData\Jornada365\RebootManager`: herança removida; SYSTEM e Administradores com controle total; Usuários só leem `Assets` e `Cache`. Estado, logs e diagnósticos desta pasta não são legíveis por usuários comuns. |
| Binários | `C:\Program Files\Jornada365\RebootManager` (gravação só por administrador). A instalação confere o SHA-256 de cada arquivo do pacote contra o `manifest.json` e recusa um pacote adulterado (código 1603). |

## Ameaças consideradas

| Ameaça | Exemplo | Mitigação |
|---|---|---|
| Falsificação | Um processo imita o pipe do serviço | `FirstPipeInstance`; o cliente recusa um servidor fora da sessão 0. |
| Falsificação | Um usuário declara outra identidade em uma mensagem | A identidade vem só do handle do pipe. |
| Adulteração | Um usuário edita o estado para zerar o ciclo | A pasta de estado não é gravável por usuários; há soma de verificação; um estado corrompido inicia um novo ciclo com carência, nunca o encurta. |
| Adulteração | Um usuário troca uma imagem por um arquivo malicioso | Só a cópia validada pelo serviço é usada; usuários não gravam no cache. |
| Adulteração | Travessia de caminho ou pontos de reanálise | Caminhos validados (sem `..`, fluxos alternativos ou caminhos de dispositivo); pontos de reanálise recusados em estado e cache. |
| Repúdio | "Nunca recebi um aviso" | Cada notificação exibida, que falhou, foi fechada ou ignorada é registrada com usuário e canal. Veja [IDs de evento](IDs-de-Evento). |
| Divulgação de informação | Logs ou diagnósticos com dados pessoais | Logs evitam conteúdo; o ZIP de diagnóstico é anonimizado por padrão; nenhum conteúdo de reunião, título de janela, áudio ou vídeo é lido; sem telemetria. Veja [Privacidade](Privacidade). |
| Negação de serviço | Inundar o pipe | Limite de taxa por processo, 64 conexões simultâneas, limites de tamanho e de tempo. |
| Negação de serviço | Loop de reinicialização | Limites de 24 horas e de reinicializações precoces; limite de tentativas e intervalo. |
| Negação de serviço | Reinicialização inesperada após uma política ruim | Política inválida desliga a reinicialização automática; trava de três chaves; política relida antes de reiniciar. |
| Elevação de privilégio | Usar o serviço para executar código | Nenhum comando aceita caminho, linha de comando ou script; o serviço nunca baixa nem executa código. |
| Elevação de privilégio | DLL planting na pasta de instalação | Pasta em `Program Files` (gravação só por administrador); publicação autossuficiente. |

## Fora do escopo

* **Administradores locais**: podem parar ou remover o serviço, alterar o registro e os arquivos. O produto não se esconde nem se protege deles e não afirma ser inviolável. Ele informa a situação por Correções e Conformidade personalizada ([Intune: Correções](Intune-Correcoes), [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada)).
* Acesso físico, ataques ao kernel e um tenant do Intune ou GPO comprometido: quem controla a política controla o produto.

## O que o produto nunca faz

* Não cria exclusões no Microsoft Defender, não altera antivírus, UAC nem a política de execução global.
* Não contorna AppLocker ou WDAC, não se oculta e não cria persistência fora do serviço, das pastas e do atalho documentados.
* Não baixa nem executa código, não guarda credenciais e não envia telemetria externa.
* Não desativa o Fast Startup nem o Windows Update e não cancela reinicializações do Windows Update, do Intune ou do Configuration Manager.

## Recomendações para quem implanta

* Restrinja quem pode editar os perfis de configuração do Intune e os GPOs do Reboot Manager: são o único caminho para habilitar a reinicialização automática.
* Comece em auditoria e valide as políticas antes de atribuir (`validate-policy`). Veja [Estratégia de implantação](Estrategia-de-Implantacao).
* Use imagens locais de identidade visual; habilite recursos remotos só quando necessário, com lista de hosts e SHA-256.
* Os executáveis (`.exe`) e os scripts publicados **não têm assinatura de código**. Com WDAC ou AppLocker, libere-os por hash ou pelo caminho de instalação `C:\Program Files\Jornada365\RebootManager\` (gravável só por administradores), ou assine-os com o certificado da sua organização antes de empacotar. Confira os downloads com o `SHA256SUMS.txt`.
* Assine os scripts com o certificado da sua organização se sua política exigir; o repositório não contém certificados nem chaves, e a assinatura é feita fora dele.
* Monitore com as Correções de saúde para detectar serviço parado ou removido.
* Mantenha o produto atualizado: apenas a versão mais recente recebe correções de segurança (veja abaixo).

## Higiene do repositório

Não há certificados, chaves privadas, tokens ou segredos no repositório. O `IntuneWinAppUtil.exe` não é redistribuído. O CI verifica que nenhum arquivo `.intunewin`, `.pfx`, `.p12`, `.key` ou `.snk` foi enviado.

## Relatar uma vulnerabilidade

Relate em particular pelo [GitHub Security Advisories](https://github.com/sesantanajr/Intune-RebootManager/security/advisories/new). **Não abra uma issue pública** para problemas de segurança. Informe a versão, o build do Windows, os passos para reproduzir e o impacto. O projeto promete confirmação em até 7 dias. Versões suportadas: a última versão publicada.

## Veja também

* [Arquitetura](Arquitetura)
* [Privacidade](Privacidade)
* [Limitações conhecidas](Limitacoes-Conhecidas)
