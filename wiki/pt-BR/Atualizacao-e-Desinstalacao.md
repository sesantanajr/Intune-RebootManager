# Atualização e desinstalação

English: [Upgrade and Uninstall](Upgrade-and-Uninstall)

Esta página descreve como atualizar o Reboot Manager sem perder o ciclo dos dispositivos, como desinstalá-lo e o que permanece depois. Em todos os casos o `Install.ps1` e o `Uninstall.ps1` **nunca reiniciam** o computador e **nunca alteram a política** de configuração: ela pertence ao Intune ou ao Group Policy.

## Atualizar

A atualização é uma nova execução do `Install.ps1` com o pacote da versão mais recente.

### O que acontece

1. O script verifica o `manifest.json` do pacote (SHA-256 de cada arquivo). Se algo não corresponder, termina com código **1603** e não toca na instalação existente.
2. Registra a versão anterior e a nova nos logs (`Installing version X (previous: Y)`).
3. Para o serviço (espera até 60 segundos) e os agentes.
4. Copia os binários para uma pasta de preparação (`...\RebootManager.staging`), renomeia a pasta antiga para `.old`, promove a nova e apaga a antiga. Uma cópia que falha não deixa a instalação pela metade.
5. Mantém **estado, cache e logs existentes**, reaplica as permissões e copia de novo as imagens de identidade visual do pacote, se houver.
6. Registra a origem de eventos e o serviço de novo, grava a nova versão em `HKLM\SOFTWARE\Jornada365\RebootManager\Version` e inicia o serviço.
7. Ao iniciar, o serviço detecta que a versão mudou e registra o evento **1800** ("Application updated from X to Y; the cycle continues").

### O ciclo continua

O estado do ciclo (último boot válido, adiamentos, prazos) é preservado. Um dispositivo que já usou três dos cinco adiamentos continua com dois. A atualização não reinicia o computador nem zera o uptime do ciclo. O teste de ponta a ponta do repositório inclui o caso "reinstalar mantém o ciclo". Veja [Testes e simulação](Testes-e-Simulacao).

### Pelo Intune

A regra de detecção do app (`Detect.ps1`) considera o app instalado quando a versão registrada é **igual ou maior** que a versão carimbada no script. Para publicar uma versão nova:

1. Gere o novo pacote e o novo `Detect.ps1` com `Build-IntunePackage.ps1` (a versão esperada é carimbada nele). Veja [Compilando o código](Compilando-o-Codigo).
2. Atualize o app Win32 existente com o novo `.intunewin` e o novo script de detecção, ou crie um novo app e use a funcionalidade de substituição do Intune. O repositório documenta o comportamento dos scripts; os detalhes de substituição e dependência são do Intune e não são verificados aqui.
3. Atribua primeiro a um grupo piloto, como na primeira implantação. Veja [Estratégia de implantação](Estrategia-de-Implantacao).

Como a detecção é "maior ou igual", um pacote **mais antigo** não substitui uma versão mais nova (o Intune a considera instalada). O `Install.ps1`, por si só, não impede um downgrade se for executado manualmente; o repositório não define uma regra de bloqueio de versões anteriores.

### Atualizar as políticas

Versões novas podem acrescentar políticas. Atualize o ADMX/ADML no Group Policy (basta substituir os arquivos) ou no Intune (veja as regras de reenvio em [Intune: importação de ADMX](Intune-Importacao-ADMX)). Valores já configurados permanecem. O produto ignora valores desconhecidos com um aviso. Leia o `CHANGELOG.md` do repositório antes de atualizar.

## Reparar

Se o serviço, as pastas ou as permissões estiverem danificados e os binários existirem, execute `Repair.ps1` (instalado em `Program Files\Jornada365\RebootManager\Scripts`). Ele recria as pastas e permissões, registra de novo a origem de eventos e o serviço e o inicia, mantendo o estado. Códigos: `0` reparado ou saudável, `1` falha, `2` binários ausentes (reimplante o app). Veja [Referência dos scripts](Referencia-dos-Scripts).

## Redefinir o estado do ciclo

Para suporte, `Reset-State.ps1` move `state.json` e seu backup para a pasta `Diagnostics` (com sufixo `.reset-<data e hora>`) e inicia o serviço. O novo ciclo parte do boot atual, com a carência da primeira instalação e o aviso mínimo, de modo que não há reinicialização imediata. A política não muda.

```powershell
& "$env:ProgramFiles\Jornada365\RebootManager\Scripts\Reset-State.ps1" -WhatIf
& "$env:ProgramFiles\Jornada365\RebootManager\Scripts\Reset-State.ps1" -Force
```

## Desinstalar

Comando de desinstalação do app Win32:

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1
```

| O que o `Uninstall.ps1` faz | Detalhe |
|---|---|
| Serviço | Para (espera até 60 segundos) e remove `J365RebootManager`. Se o serviço ficar "marcado para exclusão", ele some quando os handles forem fechados. |
| Agentes | Fecha os agentes em execução. |
| Atalho | Remove o atalho do menu Iniciar usado para o AppUserModelID, quando está dentro da pasta de programas de todos os usuários. |
| Binários | Remove `C:\Program Files\Jornada365\RebootManager` (e a pasta `Jornada365` se ficar vazia). |
| Dados | Remove `State` e `Cache`. Com `-RemoveAllData`, remove a pasta de dados inteira (inclusive `Logs`, `Assets` e `Diagnostics`). |
| Registro do produto | Remove `HKLM\SOFTWARE\Jornada365\RebootManager`, incluindo `Status`. |
| Origem de eventos | Remove `Jornada365-RebootManager` somente com `-RemoveAllData`. |

Códigos de saída: `0` sucesso, `1` falha.

### O que permanece

| Item | Observação |
|---|---|
| **Política** (`HKLM\SOFTWARE\Policies\Jornada365\RebootManager`) | **Nunca é removida pelo script.** Remova a atribuição do perfil do Intune ou do GPO para limpá-la. O desinstalador registra uma nota no log quando ela existe. |
| Logs e diagnósticos | Permanecem sem `-RemoveAllData`. Logs gravados na pasta do Intune Management Extension não pertencem à pasta de dados e permanecem mesmo com `-RemoveAllData`. |
| `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` | Chave de cada usuário (nome e ícone do toast); **não é removida** pelo script. É inofensiva sem o produto. |
| Modelo ADMX | Continua importado no Intune ou no Central Store até você removê-lo. |

### Desinstalação completa

Para remover logs e a origem de eventos, o comando precisa do parâmetro. O Intune permite informar o comando de desinstalação que você preferir:

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1 -RemoveAllData
```

Depois, remova a atribuição da política (perfil do Intune e GPO) e, se quiser, o modelo ADMX. A desinstalação sempre descarta o estado do ciclo (`State`): uma nova instalação depois dela começa um ciclo novo, com a carência da primeira instalação. Para manter o ciclo, **atualize** (reexecute o `Install.ps1`) em vez de desinstalar.

### Desinstalar sem a política

Se você desinstalar o produto e mantiver a política, os valores permanecem no registro sem efeito. Se reinstalar depois, a política antiga volta a valer imediatamente: confira os valores (`Get-Configuration.ps1`) antes de reinstalar.

## Veja também

* [Intune: app Win32](Intune-App-Win32)
* [Solução de problemas](Solucao-de-Problemas)
* [Registros de log](Registros-de-Log)
