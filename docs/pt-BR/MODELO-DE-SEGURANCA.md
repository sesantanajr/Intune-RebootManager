# Modelo de segurança

English: [Security model](../en-US/SECURITY-MODEL.md)

O produto contém um serviço que roda como LocalSystem e pode reiniciar o computador. Disso seguem duas regras:

* **Só o dono da política decide sobre reinicializações automáticas**: o administrador do Intune ou da Política de Grupo.
* **Ninguém ganha mais direitos por meio do serviço**: ele não serve para executar um programa, ler um arquivo ou mudar uma configuração.

Para relatar uma vulnerabilidade, use o [formulário privado](../../SECURITY.md#segurança-pt-br).

## Quem pode o quê

| Quem | Pode | Não pode |
|---|---|---|
| Dono da política | Decidir sobre lembretes, prazos e reinicializações automáticas | – |
| Pessoa conectada | Ver lembretes, reiniciar o computador agora, adiar e agendar até onde a política permite | Mudar a política, o prazo ou o número de adiamentos; gravar nas pastas do produto; ler o ciclo, os logs e as exportações |
| Alguém na rede | Nada. O produto não abre porta, e o seu pipe recusa quem vem da rede | – |
| Administrador local | Tudo neste computador, inclusive parar ou remover o produto | Veja os [limites](#limites) |

## Seguro por padrão

* Sem política, o produto só observa.
* Reinicializações automáticas precisam de três configurações ao mesmo tempo: `ManagementMode = 2`, `MandatoryRestart = 1`, `AuditMode = 0`.
* Uma política inválida nunca reinicia um computador. Os lembretes continuam com a última válida até a correção.
* O serviço lê a política antes de cada decisão. Uma reinicialização automática que a política não permite mais não acontece, nem no
  último segundo da contagem.
* Depois de seis reinicializações automáticas em 24 horas, ou de duas seguidas logo após uma partida do Windows quando a próxima viria
  tão cedo quanto elas, o produto espera 24 horas.

## Fronteiras

| Fronteira | Proteção |
|---|---|
| Política, `HKLM\SOFTWARE\Policies` | Só administradores e SYSTEM gravam ali. Cada valor é conferido quanto a tipo e faixa |
| Pipe entre o serviço e os lembretes | Só chamadas locais. A identidade vem do Windows, não da mensagem. Uma lista fixa de comandos, sem caminhos, linhas de comando ou scripts. 64 KB por mensagem, 10 segundos, 16 conexões por sessão, um limite de pedidos por programa. Um segundo programa não consegue tomar o nome do pipe, e os clientes recusam um servidor que não seja um serviço |
| Programa de lembretes | Iniciado pelo serviço com os direitos da pessoa conectada, nunca elevado. O serviço em si não mostra nada na tela |
| Dados, `C:\ProgramData\Jornada365\RebootManager` | Só SYSTEM e administradores; os usuários leem `Assets` e `Cache`. A pasta, e a pasta `Jornada365` acima dela, só são usadas se pertencerem ao SYSTEM ou aos administradores e não forem links, então ninguém consegue prepará-las antes da instalação. A instalação remove links e permissões estranhas que estiverem dentro |
| Programas, `C:\Program Files\Jornada365\RebootManager` | Só administradores gravam ali. O instalador compara cada arquivo com o SHA-256 do `manifest.json`, recusa arquivos desconhecidos e registra o caminho do serviço entre aspas |
| As suas imagens | Copiadas pelo serviço depois de uma verificação: PNG, JPEG ou ICO, 2 MB, 4096 pixels, sem links. Imagens da web vêm desligadas; com elas, só `https`, só hosts da sua lista, também depois de um redirecionamento, e um SHA-256 se você quiser |

## Ameaças

| Ameaça | Resposta |
|---|---|
| Um programa se passa pelo serviço, ou uma pessoa se passa por outra | Veja o pipe acima |
| Uma pessoa muda o ciclo para escapar da reinicialização | Ela não consegue gravar ali. O arquivo tem soma de verificação e uma cópia; se ambos estiverem danificados, começa um novo ciclo com carência, nunca com uma reinicialização imediata |
| "Nunca recebi um aviso" | Cada lembrete mostrado, com falha, fechado ou ignorado é registrado, com o nome da pessoa e o canal, assim como cada reinicialização agendada e cancelada |
| Logs ou exportações revelam dados pessoais | Nenhum conteúdo é registrado. Uma exportação troca nomes e endereços ([Privacidade](../../wiki/pt-BR/Privacidade.md)) |
| Um programa inunda o pipe | Os limites acima. O prazo e a reinicialização não dependem do pipe |
| O serviço deixa de funcionar e ninguém percebe | Erros repetidos viram eventos no log Aplicativo e encerram o processo, para que o Windows o inicie de novo. A correção de saúde pergunta ao próprio serviço |
| Uma biblioteca ou programa errado é carregado com os direitos do serviço | Só administradores gravam na pasta, toda biblioteca que não faz parte do Windows está no pacote e na lista dele, o caminho está entre aspas |

## O que o produto nunca faz

* Não cria exclusões no Microsoft Defender e não altera o UAC nem a política de execução.
* Não baixa código, não executa código de outro lugar, não guarda credenciais e não envia telemetria.
* Não se esconde e não deixa nada fora do seu serviço, das suas pastas, das suas chaves de registro e de um atalho.
* Não desliga a Inicialização Rápida nem o Windows Update e nunca cancela uma reinicialização do Windows Update, do Intune ou do
  Configuration Manager.

## Limites

* **Administradores locais podem desligá-lo.** Eles podem parar ou remover o serviço e mudar seus valores. O produto não finge impedir
  isso. A correção de saúde e a conformidade personalizada mostram.
* Quem controla o seu tenant do Intune ou a sua Política de Grupo controla as reinicializações.
* **Quem pode executar um programa também pode manter o arquivo dele aberto**, e então o Windows não deixa ninguém substituí-lo. Quem faz
  isso de propósito pode atrasar uma atualização e, no momento em que os arquivos são trocados, manter o produto parado até o programa
  dele terminar. O log diz qual é o arquivo. A próxima tentativa do Intune, ou a correção de saúde, coloca tudo em ordem.
* Acesso físico e ataques ao kernel do Windows não estão cobertos.

## Arquivos de uma versão

* Um workflow do GitHub Actions os compila, testa e publica a partir de uma tag deste repositório. Cada arquivo tem um atestado que o liga ao
  workflow e ao commit: `gh attestation verify <arquivo> --repo sesantanajr/Intune-RebootManager`.
* O `SHA256SUMS.txt` traz as somas de verificação.
* Os programas e scripts **não têm assinatura de código**. Onde uma assinatura for exigida, gere o pacote com o seu próprio certificado
  ([como fazer](../../wiki/pt-BR/Compilando-o-Codigo.md#a-sua-assinatura)). Com o App Control ou o AppLocker você também pode liberá-los por hash.
* O repositório não contém certificados, chaves nem tokens, e o `IntuneWinAppUtil.exe` não é repassado. O CI procura arquivos esquecidos.

## Lista para administradores

1. Instale pelo Intune ou por outra ferramenta que rode como SYSTEM, nunca de uma pasta em que os usuários possam gravar.
2. Limite quem pode editar o perfil ou o GPO do Reboot Manager. É ali que as reinicializações são permitidas.
3. Confira uma política antes de atribuí-la: `RebootManager.Diagnostics.exe validate-policy --file <arquivo>`.
4. Atribua a correção de saúde ([Intune: Correções](../../wiki/pt-BR/Intune-Correcoes.md)).
5. Deixe `AllowRemoteBranding` desligado. Se precisar dele, liste os hosts e fixe as imagens pelo SHA-256.
6. Use a versão mais recente. Só ela recebe correções de segurança.
