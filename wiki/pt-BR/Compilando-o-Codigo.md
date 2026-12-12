# Compilando o código

English: [Building from Source](Building-from-Source)

Cada [versão publicada](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) traz quatro arquivos: o `.intunewin` x64 (Intel/AMD), o `.intunewin` ARM64, o `Intune-RebootManager-<versão>-Intune-files.zip` (ADMX/ADML e scripts do Intune) e o `SHA256SUMS.txt`; compile só se quiser gerar tudo você mesmo. Esta página mostra como compilar o Reboot Manager, executar os testes e gerar o pacote para o Intune. A compilação e o empacotamento são feitos em uma **estação de build Windows**; nada aqui precisa ser executado em um dispositivo gerenciado e **nenhum comando reinicia o computador**. O repositório publica os binários como autossuficientes (self-contained), então o dispositivo de destino não precisa instalar o .NET.

## Pré-requisitos

| Item | Detalhe |
|---|---|
| Sistema | Windows para publicar o agente WPF e gerar o pacote. O CI usa um runner `windows-2025`. |
| .NET SDK | Versão do `global.json`: `10.0.100`, com `rollForward = latestFeature`. |
| PowerShell | Windows PowerShell 5.1 ou superior (os scripts de build têm `#Requires -Version 5.1`). |
| Destinos | `win-x64` e `win-arm64`. A arquitetura ARM64 é compilada pelo script, mas não há teste em dispositivo ARM64 registrado no repositório. |
| `IntuneWinAppUtil.exe` | Opcional, apenas para gerar o `.intunewin`. Baixe-o da Microsoft; ele não faz parte do repositório. |

Os projetos usam `net10.0` (Core e IPC) e `net10.0-windows10.0.19041.0` (Service, UI e Diagnostics); a UI usa WPF. A versão do produto vem de `RmVersion` em `Directory.Build.props` (`1.0.0`).

## Estrutura do código

| Projeto | Função |
|---|---|
| `src/RebootManager.Core` | Motor de decisão, calculadoras de prazo e adiamento, política, validação, estado e textos. Sem dependência de Windows, testável em qualquer sistema. |
| `src/RebootManager.IPC` | Contratos da comunicação entre serviço e agente. |
| `src/RebootManager.Service` | Serviço `J365RebootManager` (LocalSystem). |
| `src/RebootManager.UI` | Agente do usuário (WPF) e modo de pré-visualização. |
| `src/RebootManager.Diagnostics` | CLI de diagnóstico. |
| `tests/` | xUnit, Pester, validação de ADMX e E2E. Veja [Testes e simulação](Testes-e-Simulacao). |

## Compilar e testar

Na raiz do repositório:

```powershell
dotnet build RebootManager.slnx -c Release
dotnet test tests/RebootManager.Core.Tests -c Release
```

Verificações que não dependem de Windows (as mesmas do CI no job `static`):

```bash
python3 tools/generate.py --check
python3 -m unittest discover -s tests/ADMX -v
python3 tools/check_links.py
```

`tools/generate.py --check` confirma que todos os arquivos derivados do catálogo `tools/policy_catalog.py` estão atualizados: ADMX e ADML, o catálogo, as configurações, os enums e os perfis em C#, a referência de políticas (en-US e pt-BR), a matriz de rastreabilidade (Markdown e CSV) e os perfis de exemplo (JSON e `.reg`). Para regenerar depois de alterar o catálogo, execute `python3 tools/generate.py`.

## Publicar os binários

```powershell
.\build\Build.ps1
.\build\Build.ps1 -Runtime win-x64,win-arm64
```

| Parâmetro | Padrão | Descrição |
|---|---|---|
| `-Runtime` | `win-x64` | `win-x64` e/ou `win-arm64`. |
| `-Configuration` | `Release` | `Release` ou `Debug`. |
| `-SkipTests` | desligado | Pula o `dotnet test` que o script executa antes de publicar. |
| `-Version` | `RmVersion` | Substitui a versão (`x.y.z`). |
| `-OutputRoot` | `out` na raiz do repositório | Pasta de saída. |

O script executa os testes unitários, publica Service, Diagnostics e UI (nessa ordem) em `out\<rid>\bin` e confirma a presença de `RebootManager.Service.exe`, `RebootManager.UI.exe` e `RebootManager.Diagnostics.exe`. Saída: código 0 em sucesso e 1 em falha.

## Gerar o pacote do Intune

```powershell
.\build\Build-IntunePackage.ps1 -Runtime win-x64
.\build\Build-IntunePackage.ps1 -Runtime win-x64 -AssetsPath C:\Marca -IntuneWinAppUtilPath C:\Ferramentas\IntuneWinAppUtil.exe
```

| Parâmetro | Descrição |
|---|---|
| `-Runtime` | `win-x64` ou `win-arm64`. |
| `-OutputRoot` | Pasta de saída (mesmo padrão do `Build.ps1`). |
| `-Version` | Versão carimbada no pacote. |
| `-AssetsPath` | Pasta com logotipo, banner e ícone (`.png`, `.jpg`, `.jpeg`, `.ico`) copiada para `Assets\` do pacote. |
| `-IntuneWinAppUtilPath` | Caminho do `IntuneWinAppUtil.exe`. Se informado, o script gera o `.intunewin`. |

O script produz duas pastas:

| Pasta | Conteúdo |
|---|---|
| `out\package-<rid>` | O que será empacotado: `Install.ps1`, `Uninstall.ps1`, `Repair.ps1`, `Scripts\`, `bin\`, `Assets\` (opcional), `manifest.json` (SHA-256 de cada arquivo) e `SHA256SUMS.txt`. |
| `out\intune-<rid>` | O que você sobe ao Intune: o `Detect.ps1` carimbado com a versão esperada (UTF-8 com BOM), os scripts de Correções, os arquivos de Conformidade Personalizada e, se o utilitário foi informado, o `.intunewin`. |

Quando `-IntuneWinAppUtilPath` é informado, o script executa `IntuneWinAppUtil.exe -c <pasta do pacote> -s Install.ps1 -o <pasta intune> -q`. O nome do arquivo `.intunewin` resultante vem do utilitário da Microsoft e não é definido pelo repositório.

O `Install.ps1` confere o `manifest.json` antes de copiar qualquer arquivo e recusa um pacote adulterado. Veja [Intune: app Win32](Intune-App-Win32) para o uso do pacote e [Modelo de segurança](Modelo-de-Seguranca).

## Ao contribuir

* Nunca dispare uma reinicialização real em testes. O E2E recusa executar fora do CI, a menos que `RM_E2E_ALLOWED=1` esteja definido, e só usa o modo de auditoria e o perfil NotificationOnly.
* Os scripts do produto são ASCII puro e compatíveis com Windows PowerShell 5.1 (sem operadores exclusivos do PowerShell 7). O Pester verifica isso.
* Não inclua segredos, arquivos `.intunewin` ou binários no repositório.
* Mantenha o catálogo `tools/policy_catalog.py` como fonte única das políticas e regenere os arquivos com `tools/generate.py`.

## Veja também

* [Testes e simulação](Testes-e-Simulacao)
* [Referência dos scripts](Referencia-dos-Scripts)
* [Arquitetura](Arquitetura)
