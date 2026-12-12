# Identidade visual

English: [Branding](Branding)

O Reboot Manager é white-label: você define nomes, cores, logotipo, banner, ícone, tema, mensagens e links de suporte, e nenhum nome de fornecedor é exibido quando esses valores estão configurados. Esta página explica cada política de identidade, os formatos e limites das imagens, a origem remota opcional e como o serviço valida tudo antes de o usuário ver. Problemas de identidade visual **nunca interrompem a solução**: imagens ausentes ou inválidas são substituídas pelas imagens internas.

## Como fica

| Tema claro, aviso | Tema escuro, contagem final |
|---|---|
| ![Janela de lembrete, estágio Warning, tema claro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-Warning-light.png) | ![Janela de lembrete, contagem final, tema escuro](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/pt-BR-FinalCountdown-dark.png) |

*Modo de pré-visualização com dados de exemplo.*

## Nomes

| Política | Valor | Padrão | Uso |
|---|---|---|---|
| Configurar o Nome da Empresa | `CompanyName` | vazio | Cabeçalho da janela e variável `{CompanyName}`. Até 100 caracteres. Texto simples, nunca interpretado como código, HTML ou XAML. |
| Configurar o Nome do Departamento | `DepartmentName` | vazio | Assinatura das mensagens e variável `{DepartmentName}`. Até 100 caracteres. Quando vazio, usa o texto interno "Suporte de TI". |
| Configurar o Nome de Exibição da Aplicação | `ApplicationDisplayName` | "Reboot Manager" | Janela, área de notificação e remetente do toast. Até 64 caracteres. Também nomeia o atalho do menu Iniciar que carrega o AppUserModelID. |

## Imagens

| Política | Valor | Uso | Observação |
|---|---|---|---|
| Configurar o Logo da Empresa | `LogoPath` | Cabeçalho da janela e logotipo do toast | Imagem interna quando vazio ou inválido. |
| Configurar o Banner Corporativo | `BannerPath` | Faixa no topo da janela | Tamanho recomendado 1040x240. |
| Configurar o Ícone da Notificação | `NotificationIconPath` | Ícone da área de notificação e registro do remetente do toast | O ícone da área de notificação só é carregado a partir de arquivos `.ico`. |

Requisitos de cada imagem:

* **Formatos:** PNG, JPG e ICO.
* **Tamanho:** no máximo 2 MB e 4096 px de largura ou altura.
* **Validação:** os primeiros bytes (assinatura) precisam corresponder ao formato; dimensões são checadas; um SHA-256 opcional fixa a imagem.
* **Locais aceitos:** caminho local absoluto (por exemplo `C:\ProgramData\Jornada365\RebootManager\Assets\logo.png`), caminho UNC (`\\servidor\compartilhamento\arquivo.png`) ou URL `https://`.
* **Rejeitados:** caminhos relativos, segmentos `..`, caminhos de dispositivo (`\\?\`, `\\.\`), fluxos de dados alternativos, esquemas que não sejam `https`, URLs com credenciais, arquivos que sejam links ou pontos de reanálise e extensões fora de `.png`, `.jpg`, `.jpeg` e `.ico`.

O instalador copia para `C:\ProgramData\Jornada365\RebootManager\Assets` os arquivos `.png`, `.jpg`, `.jpeg` e `.ico` de até 2 MB que estiverem na pasta `Assets` do pacote (opção `-AssetsPath` de `Build-IntunePackage.ps1`). Os usuários têm leitura em `Assets` e `Cache`; só administradores e SYSTEM escrevem.

### Cópia validada

O serviço (LocalSystem) lê a imagem, valida e grava uma **cópia protegida** no cache (`Cache\<tipo>-<16 primeiros caracteres do SHA-256>.<extensão>`). O agente usa **somente** essa cópia, de modo que um usuário que substitua o arquivo original não consegue injetar uma imagem. Arquivos do cache que deixam de ser usados são apagados.

## Recursos remotos (opcional)

Por padrão, `AllowRemoteBranding = 0`: caminhos UNC e URLs `https://` são recusados e a imagem interna é usada. Para habilitar:

| Política | Valor | Detalhe |
|---|---|---|
| Configurar Recursos Remotos de Identidade | `AllowRemoteBranding` | Habilita o serviço a copiar imagens de UNC ou https para o cache protegido. |
| (mesma política) | `AllowedBrandingHosts` | Lista de hosts permitidos, separados por vírgula (até 512 caracteres). Somente esses hosts são aceitos, inclusive após redirecionamentos. |
| Configurar o Hash dos Recursos de Identidade | `LogoSha256`, `BannerSha256`, `IconSha256` | SHA-256 opcional (64 caracteres hexadecimais). Imagem com hash diferente é rejeitada e a interna é usada. |

Regras do download: somente `https`, host na lista, sem credenciais na URL, no máximo 4 requisições encadeadas (a original e seus redirecionamentos, cada um revalidado contra a lista), tempo limite de 15 segundos, tamanho máximo de 2 MB, sem cookies. Para caminhos UNC, o nome do servidor também precisa estar na lista de hosts, e o acesso usa a **conta do computador**. Se `AllowRemoteBranding` está habilitada e a lista de hosts está vazia, o validador avisa e as imagens remotas são rejeitadas. Os arquivos baixados são validados e nunca executados.

> Prefira imagens locais distribuídas pelo próprio pacote ou por uma política do Intune. Use origem remota apenas quando precisar atualizar a imagem sem reimplantar, e fixe o SHA-256.

## Cores e tema

| Política | Valor | Padrão | Uso |
|---|---|---|---|
| Configurar a Cor Primária | `PrimaryColor` | `#0F6CBD` | Destaque do cabeçalho e do botão principal. |
| Configurar a Cor Secundária | `SecondaryColor` | `#0A3D73` | Segunda cor do gradiente do cabeçalho. |
| Configurar as Cores de Status | `WarningColor` | `#F7B500` | Indicador do estágio Warning. |
| (mesma política) | `CriticalColor` | `#C42B1C` | Indicador dos estágios Critical e FinalCountdown. |
| Configurar o Tema | `ThemeMode` | `0` System | `0` System, `1` Light, `2` Dark. |

* As cores usam o formato `#RRGGBB`. Um valor inválido gera aviso e a cor interna é usada.
* A cor do texto é escolhida automaticamente pelo contraste. Se a cor de destaque for muito escura no tema escuro, ela é ajustada para manter a leitura.
* `System` segue o modo de aplicativos do Windows do usuário. O **alto contraste sempre prevalece** sobre suas cores: o aplicativo usa as cores do sistema. Veja [Acessibilidade](Acessibilidade).
* Os estágios também são identificados pelo título e pelo texto, nunca só pela cor.

## Suporte

| Política | Valor | Regra |
|---|---|---|
| Configurar a URL de Suporte Corporativo | `SupportUrl` | Somente `https://`, sem credenciais. Outros esquemas são rejeitados e o link é ocultado. |
| Configurar o E-mail de Suporte | `SupportEmail` | Endereço de e-mail válido; também disponível como `{SupportEmail}`. Inválido: oculto. |
| Configurar o Telefone de Suporte | `SupportPhone` | Somente dígitos, espaços e `+ ( ) -`; disponível como `{SupportPhone}`. |
| Configurar o Texto do Botão de Suporte | `SupportButtonText` | Até 40 caracteres; vazio usa "Obter ajuda". |

O botão de suporte aparece quando `ShowSupportLink` está habilitada e há URL https ou e-mail.

## Exemplo mínimo

| Valor | Dado |
|---|---|
| `CompanyName` | `Contoso` |
| `DepartmentName` | `Suporte de TI` |
| `ApplicationDisplayName` | `Gerenciador de Reinicialização` |
| `LogoPath` | `C:\ProgramData\Jornada365\RebootManager\Assets\logo.png` |
| `PrimaryColor` | `#0F6CBD` |
| `SupportUrl` | `https://suporte.contoso.com` |

Valide com `RebootManager.Diagnostics.exe validate-policy` e visualize com `RebootManager.Diagnostics.exe preview --stage Warning --lang pt-BR`. Veja [CLI de diagnóstico](CLI-de-Diagnostico).

## Problemas de identidade nos logs

Cada imagem rejeitada gera o evento 2200 no log do serviço, com o motivo (por exemplo "Host ... is not in the allowed list" ou "Remote branding resources are disabled by policy"). Veja [Registros de log](Registros-de-Log) e [Solução de problemas](Solucao-de-Problemas).

## Veja também

* [Variáveis de mensagem](Variaveis-de-Mensagem)
* [Notificações](Notificacoes)
* [Referência de políticas](Referencia-de-Politicas)
