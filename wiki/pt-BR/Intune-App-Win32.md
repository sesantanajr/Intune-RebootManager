# Intune: app Win32

English: [Intune Win32 App](Intune-Win32-App)

Os arquivos prontos (`Intune-RebootManager-<versão>-x64-Intel-AMD.intunewin`, a variante `ARM64` para dispositivos Arm e o `Intune-RebootManager-<versão>-Intune-files.zip`, com o script de detecção em `Win32-app\Detect.ps1`) estão anexados à [versão mais recente](https://github.com/sesantanajr/Intune-RebootManager/releases/latest). Esta página explica como implantar o Reboot Manager como **app Win32** no Microsoft Intune: gerar o `.intunewin`, preencher os comandos de instalação e desinstalação, configurar a detecção e atribuir o app. O app instala os binários, o serviço e o agente; **as políticas são enviadas à parte** (veja [Intune: importação de ADMX](Intune-Importacao-ADMX)). Uma instalação nova apenas audita e não notifica nem reinicia ninguém.

**Passo a passo com capturas de tela:** passo 3 do [Guia de implantação](Implantacao-no-Intune-Passo-a-Passo).

![Configurações de programa do app Win32](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/23-win32-program.png)

## Antes de começar

* Baixe da [versão mais recente](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) o `.intunewin` da arquitetura dos dispositivos e o `Intune-files.zip`. Se preferir gerar o pacote você mesmo, veja [Compilando o código](Compilando-o-Codigo) (o utilitário `IntuneWinAppUtil.exe` da Microsoft não faz parte do repositório).
* Confirme os [Requisitos](Requisitos): Windows 10 22H2 ou Windows 11. Não há teste do produto em hardware ARM64 registrado no repositório.
* Planeje o piloto em [Estratégia de implantação](Estrategia-de-Implantacao).

## O que subir ao Intune

| Arquivo | Origem | Uso |
|---|---|---|
| `.intunewin` | `…-x64-Intel-AMD.intunewin` (Intel/AMD) ou `…-ARM64.intunewin` (Arm) da versão publicada; ou gerado de `out\package-<rid>` | Conteúdo do app. |
| `Detect.ps1` | `Win32-app\Detect.ps1` do `Intune-files.zip` (o mesmo para x64 e ARM64); ou `out\intune-<rid>\Detect.ps1` | Script de detecção, já carimbado com a versão do pacote. |

O `.intunewin` contém `Install.ps1`, `Uninstall.ps1`, `Repair.ps1`, `Scripts\`, `bin\`, `Assets\` (se informado), `manifest.json` e `SHA256SUMS.txt`. Use sempre o `Detect.ps1` da versão publicada (ou de `out\intune-<rid>`), não o de `scripts\Install`: só ele tem a versão esperada carimbada.

## Configurações do app

| Campo no Intune | Valor |
|---|---|
| Tipo de app | App do Windows (Win32) |
| Arquivo do pacote do app | O `.intunewin` gerado |
| Comando de instalação | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1` |
| Comando de desinstalação | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1` |
| Comportamento de instalação | **Sistema** |
| Regra de detecção | Script personalizado: `Win32-app\Detect.ps1` do `Intune-files.zip` |
| Executar script como processo de 32 bits em clientes de 64 bits | **Não** (a detecção deve rodar em 64 bits) |

Os campos abaixo não vêm do repositório; a recomendação decorre do comportamento dos scripts, e os nomes exatos dos campos no portal podem variar:

| Campo | Sugestão |
|---|---|
| Impor verificação de assinatura de script | Não: os scripts do pacote não são assinados. |
| Comportamento de reinicialização do dispositivo | Nenhuma ação específica: o `Install.ps1` e o `Uninstall.ps1` **nunca reiniciam** o computador. |
| Códigos de retorno | Mantenha os padrões do Intune. O `Install.ps1` retorna `0` (sucesso), `1` (falha) ou `1603` (a verificação do pacote falhou); o `Uninstall.ps1` retorna `0` ou `1`. |
| Requisitos | Arquitetura e versão mínima do Windows conforme [Requisitos](Requisitos). |

> Os comandos usam `-ExecutionPolicy Bypass` apenas no processo do instalador. O produto não altera a política de execução do computador.

## O que o Install.ps1 faz

1. Se estiver em um processo de 32 bits, relança a si mesmo em 64 bits pelo `SysNative`.
2. Verifica o `manifest.json`: confere o SHA-256 de cada arquivo. Se algo não corresponder, termina com **1603** sem tocar na instalação existente.
3. Para o serviço e os agentes em execução.
4. Copia os binários para uma pasta temporária e a renomeia para `C:\Program Files\Jornada365\RebootManager` (cópia de preparação seguida de renomeação).
5. Copia `Scripts\`, `Uninstall.ps1`, `Repair.ps1` e `manifest.json` para `Program Files\Jornada365\RebootManager\Scripts`.
6. Cria `C:\ProgramData\Jornada365\RebootManager` com `State`, `Cache`, `Assets`, `Logs` e `Diagnostics` e aplica as permissões: SYSTEM e Administradores com controle total; Usuários só com leitura em `Assets` e `Cache`.
7. Copia os recursos de identidade visual do pacote (`.png`, `.jpg`, `.jpeg` e `.ico` de até 2 MB) para `Assets`.
8. Registra a origem de eventos `Jornada365-RebootManager`, instala e configura o serviço (`J365RebootManager`, início automático com atraso, ações de recuperação) e grava a chave do produto (`Version`, `InstallPath`, `InstalledUtc`).
9. Inicia o serviço e aguarda até 60 segundos.

O script **nunca** reinicia o computador e não altera política, Microsoft Defender, UAC, política de execução ou Windows Update. O log `J365-RebootManager-Install.log` fica em `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs` quando essa pasta existe e, caso contrário, em `C:\ProgramData\Jornada365\RebootManager\Logs`. Parâmetro opcional: `-NoStart`, que instala sem iniciar o serviço.

Uma reinstalação ou atualização preserva o estado do ciclo: o cálculo do prazo continua de onde estava. Veja [Atualização e desinstalação](Atualizacao-e-Desinstalacao).

## Regra de detecção

O `Detect.ps1` considera o app instalado quando **todas** estas condições são verdadeiras:

* o serviço `J365RebootManager` existe;
* `RebootManager.Service.exe` e `RebootManager.UI.exe` existem em `Program Files\Jornada365\RebootManager`;
* o valor `Version` em `HKLM\SOFTWARE\Jornada365\RebootManager` é igual ou maior que a versão carimbada no script.

Quando detectado, o script escreve `Jornada 365 Reboot Manager <versão> detected.` e termina com código 0. O Intune trata "código 0 com texto na saída padrão" como detectado; sem saída, como não detectado. O script termina sempre com 0 e nunca escreve em STDERR. Como a comparação é "maior ou igual", uma versão mais nova já instalada não é reinstalada por um pacote mais antigo.

## Atribuição

1. Atribua primeiro a um **grupo piloto** como *Obrigatório* (dispositivos, não usuários: o serviço roda por dispositivo).
2. Atribua a política em auditoria ao mesmo grupo (veja a próxima seção).
3. Revise os logs e o status; só então avance. Veja [Estratégia de implantação](Estrategia-de-Implantacao) e [Perfis de referência](Perfis-de-Referencia).

### Política antes ou depois do app

Sem política, o produto usa os padrões, que somente auditam: o ciclo é calculado, nada é exibido e nada reinicia. Isso torna seguro instalar o app antes de enviar a política. Para aplicar uma política desde o primeiro minuto, atribua o perfil de configuração ao mesmo grupo e aceite que a ordem entre os dois é decidida pelo Intune.

## Verificação em um dispositivo piloto

Em um prompt de PowerShell elevado:

```powershell
Get-Service J365RebootManager
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" status
& "$env:ProgramFiles\Jornada365\RebootManager\Scripts\Get-Status.ps1"
```

Veja [CLI de diagnóstico](CLI-de-Diagnostico) e [Status e relatórios](Status-e-Relatorios). Em caso de falha, consulte o log do Intune Management Extension em `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs` e o `J365-RebootManager-Install.log`; veja [Solução de problemas](Solucao-de-Problemas).

## Desinstalação

O comando `Uninstall.ps1` remove o serviço, os agentes, o atalho do menu Iniciar, os binários, o estado e o cache e a chave do produto (incluindo `Status`). **A política (`HKLM\SOFTWARE\Policies\Jornada365\RebootManager`) não é tocada.** Veja [Atualização e desinstalação](Atualizacao-e-Desinstalacao).

## Reparo

`Repair.ps1` recria as pastas de dados e suas permissões, registra de novo a origem de eventos e o serviço (caminho do binário, início automático com atraso e ações de recuperação) e inicia o serviço, sem reinstalar e mantendo o estado do ciclo. Se os binários estiverem ausentes, ele termina com código 2: reimplante o app Win32. Está instalado em `Program Files\Jornada365\RebootManager\Scripts` e é chamado pela correção de integridade descrita em [Intune: Correções](Intune-Correcoes) quando o serviço não está registrado.

## Atualizar o app

Baixe o `.intunewin` da nova versão (ou gere um com versão maior) e substitua o conteúdo do app. Como o `Install.ps1` atualiza no lugar, não é preciso substituição (supersedence). Na mesma alteração, troque o script de detecção pelo `Win32-app\Detect.ps1` da mesma versão (ele é carimbado com a versão), para que dispositivos com a versão antiga sejam detectados como desatualizados.

## Problemas na instalação

| Sintoma | O que verificar |
|---|---|
| O Intune informa falha com código 1603 | O pacote foi alterado ou está incompleto: baixe de novo, confira com o `SHA256SUMS.txt` (`Get-FileHash <arquivo> -Algorithm SHA256`) e envie outra vez. O `J365-RebootManager-Install.log` registra o erro de verificação. |
| O Intune mostra "não detectado" depois de instalar | A detecção rodou em 32 bits, ou a versão carimbada é maior que a instalada. |
| O app aparece como **Not applicable** | O requisito não corresponde ao dispositivo: pacote x64 em um dispositivo Arm, ou Windows abaixo do mínimo. Use o pacote ARM64 nos dispositivos Arm. |
| O app nunca instala em um dispositivo | Foi atribuído a um grupo de usuários cujo usuário não entrou, ou o dispositivo não está no grupo. Atribua a grupos de **dispositivos**: o serviço roda por dispositivo. |
| O serviço não inicia | `Get-Status.ps1`, o log de eventos *Application* (origem `Jornada365-RebootManager`) e o log de instalação. Execute o `Repair.ps1` como SYSTEM. |

Mais em [Solução de problemas](Solucao-de-Problemas).

## Veja também

* [Intune: importação de ADMX](Intune-Importacao-ADMX)
* [Referência dos scripts](Referencia-dos-Scripts)
* [Modelo de segurança](Modelo-de-Seguranca)
