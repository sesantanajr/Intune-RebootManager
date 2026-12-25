# Compilando o código

English: [Building from Source](Building-from-Source)

Você só precisa desta página para usar a sua própria assinatura, colocar as suas imagens no pacote ou fazer as suas alterações. Todo o resto está na [release](Baixar). Nada aqui reinicia ou altera o computador que compila.

## Você precisa de

| | |
|---|---|
| Windows | Windows 10 versão 1809 ou posterior, ou Windows 11, com Windows PowerShell 5.1 |
| .NET SDK 10 | A versão do `global.json`. Ele só compila; os programas rodam no .NET Framework que faz parte do Windows |
| Python 3.10 ou posterior | Só quando você altera políticas ou documentação |
| [Microsoft Win32 Content Prep Tool](https://github.com/microsoft/Microsoft-Win32-Content-Prep-Tool) | Só para o arquivo `.intunewin`. É da Microsoft e não faz parte do repositório |

## Dois comandos

```powershell
.\build\Build.ps1
.\build\Build-IntunePackage.ps1 -IntuneWinAppUtilPath C:\Tools\IntuneWinAppUtil.exe
```

O primeiro executa os testes unitários e compila. O segundo cria o pacote. Uma única compilação serve para x64 e ARM64.

| Pasta | Conteúdo |
|---|---|
| `out\bin` | Os três programas e suas bibliotecas, 2 MB |
| `out\package` | A instalação: `Install.ps1`, `Repair.ps1`, `Uninstall.ps1`, `bin`, `Scripts`, os seus `Assets` e o `manifest.json` com o SHA-256 de cada arquivo |
| `out\intune` | O que você envia ao Intune além do app: ADMX e ADML, script de detecção, conformidade personalizada, Correções |
| `out\release` | O mesmo de uma release: `.intunewin`, os dois arquivos ZIP e `SHA256SUMS.txt` |

Sem `-IntuneWinAppUtilPath`, tudo é criado, menos o arquivo `.intunewin`.

## As suas imagens no pacote

```powershell
.\build\Build-IntunePackage.ps1 -AssetsPath C:\Marca -IntuneWinAppUtilPath C:\Tools\IntuneWinAppUtil.exe
```

Os arquivos PNG, JPG e ICO dessa pasta são instalados em `C:\ProgramData\Jornada365\RebootManager\Assets`, onde as políticas de identidade visual podem usá-los ([Identidade visual](Identidade-Visual)).

Só para as imagens não é preciso compilar: extraia o `Intune-RebootManager-2.0.0-Package.zip` da [release](Baixar), coloque-as em uma pasta chamada `Assets` ao lado do `Install.ps1` e crie o arquivo `.intunewin` a partir dessa pasta com `IntuneWinAppUtil.exe -c <pasta> -s Install.ps1 -o <pasta de saída>`.

## A sua assinatura

A release não é assinada com um certificado de assinatura de código. Se a sua organização só permite programas ou scripts assinados (política de execução *AllSigned*, App Control for Business, algumas regras de redução da superfície de ataque), assine o pacote com o seu certificado:

```powershell
.\build\Build-IntunePackage.ps1 -SigningCertificateThumbprint <impressão digital> -IntuneWinAppUtilPath C:\Tools\IntuneWinAppUtil.exe
```

O certificado, com a chave privada, precisa estar no repositório de certificados do seu usuário ou do computador. O script assina os programas, os módulos e todos os scripts, inclusive os do Intune, e só depois calcula as somas de verificação. `-TimestampServer` define outro servidor de carimbo de tempo; um texto vazio assina sem carimbo, e essa assinatura deixa de valer quando o certificado vence.

## Todos os parâmetros

| Script | Parâmetro | Significado |
|---|---|---|
| `Build.ps1` | `-SkipTests` | Compila sem os testes unitários |
| os dois | `-Version x.y.z` | Outra versão que não a `RmVersion` do `Directory.Build.props` |
| os dois | `-OutputRoot` | Outra pasta que não `out` |
| `Build-IntunePackage.ps1` | `-IntuneWinAppUtilPath`, `-AssetsPath`, `-SigningCertificateThumbprint`, `-TimestampServer` | Veja acima |

Os dois retornam 0 para sucesso e 1 para falha.

## Alterar uma política

O `tools/policy_catalog.py` é a única fonte das políticas. Depois de uma alteração, execute:

```powershell
python tools/generate.py
```

Ele grava os arquivos ADMX e ADML, o catálogo em C#, a [referência de políticas](Referencia-de-Politicas), a matriz de rastreabilidade e os exemplos. Não edite esses arquivos à mão: o CI os compara.

## Publicar uma release

1. Defina a `RmVersion` no `Directory.Build.props`, acrescente uma seção ao `CHANGELOG.md` e descreva a versão em `.github/release-notes.md`, com uma linha para cada parágrafo. O `python tools/check_links.py` aponta os links de download que ainda têm o número antigo.
2. Faça o merge em `main` e espere o CI ficar verde.
3. Envie uma tag como `v2.0.0` nesse commit. O GitHub não deixa o fluxo publicar um commit cujos arquivos de workflow sejam diferentes dos de `main`.
4. Publique a wiki com o Git Bash: `tools/publish-wiki.sh` mostra o que mudaria e `tools/publish-wiki.sh --push` publica.

Depois do passo 3, o GitHub confere se as três versões coincidem, gera o pacote uma única vez, executa [todos os testes](Testes-e-Simulacao) com ele e publica exatamente os arquivos que foram testados, com somas de verificação e uma prova de origem (atestado). Se o fluxo for iniciado à mão, ele cria um rascunho.

## O código

| Pasta | Conteúdo |
|---|---|
| `src/RebootManager.Core` | As decisões: ciclo, prazos, adiamentos, política, estado, textos. Sem API do Windows |
| `src/RebootManager.IPC` | As mensagens entre o serviço e o agente |
| `src/RebootManager.Service` | O serviço do Windows |
| `src/RebootManager.UI` | O agente com janela, notificação e ícone na bandeja (WPF) |
| `src/RebootManager.Diagnostics` | A ferramenta de linha de comando |
| `scripts` | Instalação, suporte, detecção, Correções, conformidade personalizada |
| `tests` | Veja [Testes e simulação](Testes-e-Simulacao) |

Os motivos da escolha do runtime e do tipo de instalador estão registrados em [docs/adr](https://github.com/sesantanajr/Intune-RebootManager/tree/main/docs/adr). Como contribuir: [CONTRIBUTING.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CONTRIBUTING.md).
