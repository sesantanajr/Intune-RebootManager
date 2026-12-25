# Intune: app Win32

English: [Intune Win32 App](Intune-Win32-App)

O Reboot Manager é implantado como um app Win32 que executa o `Install.ps1` como SYSTEM. Esta página lista as configurações do app, como a detecção funciona e o que significam os códigos de retorno. Ele nunca reinicia o computador e, sem política, o produto só observa: o app pode ser instalado antes de as políticas chegarem.

**Com capturas de tela:** passo 3 do [guia de implantação](Implantacao-no-Intune-Passo-a-Passo).

## Arquivos

| Arquivo | Uso |
|---|---|
| **[Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin)** | O pacote do app, para x64 e ARM64 |
| `Win32-app\Detect.ps1` do [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip) | O script de detecção. Use o da mesma release: ele contém a versão |

Para incluir as suas imagens ou a sua assinatura, gere o pacote você mesmo ([Compilando o código](Compilando-o-Codigo), [Identidade visual](Identidade-Visual)).

## Configurações do app

Os nomes são os do portal em inglês.

| Campo no Intune | Valor |
|---|---|
| App type | Windows app (Win32) |
| Installer type, Uninstaller type | Command line |
| Install command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1` |
| Uninstall command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1` |
| Allow available uninstall | Mantenha o padrão; não tem efeito com uma atribuição *Required*. Se você oferecer o app como *Available for enrolled devices*, *No* impede que os usuários o removam pelo Portal da Empresa |
| Install behavior | System |
| Device restart behavior | No specific action |
| Return codes | Mantenha a lista padrão |
| Operating system architecture | x64 **e** ARM64 |
| Minimum operating system | Windows 10 1809 |
| Detection rules | Use a custom detection script: `Detect.ps1` |
| Run script as 32-bit process | No (o script funciona nos dois) |
| Enforce script signature check | No, a menos que você assine o script |
| Supersedence | Só quando há uma versão antiga implantada: *Uninstall previous version* = **No** ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)) |
| Assignment | Required, para um grupo de **dispositivos** |
| End user notifications | *Hide all toast notifications*, se o Intune não deve avisar os usuários da instalação |

![Configurações de programa do app Win32](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/23-win32-program.png)

`-ExecutionPolicy Bypass` vale só para esse processo. O produto nunca altera a política de execução do computador.

## Códigos de retorno

| Código | Significado | No Intune |
|---|---|---|
| 0 | Instalado; o serviço funciona e responde | Sucesso |
| 1 | Falhou. A versão anterior está de volta e funcionando | Falha |
| 1603 | O pacote está danificado | Falha |
| 1618 | Outra instalação do produto em andamento, ou arquivos ou o serviço em uso | Repetição |
| 1633 | Versão do Windows, arquitetura, .NET Framework ou espaço em disco sem suporte | Falha |
| 1638 | Há uma versão mais nova instalada | Falha |

O `Uninstall.ps1` retorna 0, 1 ou 1618. O motivo de uma falha está no `J365-RebootManager-Install.log`, junto dos logs do Intune.

## Detecção

O `Detect.ps1` informa que o app está instalado quando tudo isto é verdade:

* nenhuma instalação ficou pela metade;
* o serviço `J365RebootManager` existe, aponta para o programa instalado e não está desabilitado;
* o serviço, a janela de lembrete e a ferramenta de diagnóstico estão lá e têm pelo menos a versão do script.

Nesse caso ele escreve `Jornada 365 Reboot Manager 2.0.0 detected.` Senão, não escreve nada, e o Intune entende como *not detected*. Uma versão mais nova também conta como instalada. O script funciona no PowerShell de 32 e de 64 bits e, sem assinatura, também onde o App Control ou o AppLocker restringe o PowerShell. Ele não pergunta se o serviço está em execução: isso é tarefa da [correção de saúde](Intune-Correcoes).

## O que acontece no dispositivo

1. O pacote e o computador são conferidos: somas de verificação, Windows, .NET Framework, espaço em disco.
2. Os arquivos novos são preparados enquanto uma versão instalada continua funcionando.
3. O serviço para, os arquivos são trocados e o serviço é registrado com suas ações de recuperação.
4. O instalador espera o novo serviço responder. Se ele não responder, a versão anterior volta. Se a instalação for interrompida, a próxima faz isso primeiro.

Detalhes e o caminho de volta: [Atualização e desinstalação](Atualizacao-e-Desinstalacao). O produto também aparece em *Configurações > Aplicativos*.

## Conferir um dispositivo

```powershell
Get-Service J365RebootManager
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" status
```

## Ordem sugerida

1. Atribua o app a um grupo piloto **sem** política. Ele observa.
2. Importe o ADMX e atribua o primeiro perfil ([Intune: importação de ADMX](Intune-Importacao-ADMX), [Perfis de referência](Perfis-de-Referencia)).
3. Avance em etapas: observar, lembrar, reiniciar ([Estratégia de implantação](Estrategia-de-Implantacao)).
4. Acrescente [Correções](Intune-Correcoes) e [conformidade personalizada](Intune-Conformidade-Personalizada) se precisar.

Se algo não funcionar: [Solução de problemas](Solucao-de-Problemas#instalação).
