# Atualização e desinstalação

English: [Upgrade and Uninstall](Upgrade-and-Uninstall)

Uma atualização troca a versão instalada no lugar e mantém o ciclo de reinicialização. Se algo der errado, a versão anterior volta. A desinstalação remove os programas e o ciclo, mas não toca na sua política. **Nenhuma dessas operações reinicia o computador.**

## Atualizar pelo Intune

1. Crie um novo app Win32 com os arquivos da nova release ([Intune: app Win32](Intune-App-Win32)).
2. Na página **Supersedence** (Substituição), adicione o app da versão antiga e defina *Uninstall previous version* como **No**. A versão nova troca a antiga no lugar; uma desinstalação no meio jogaria o ciclo fora.
3. Atribua o app novo primeiro a um grupo piloto e depois aos grupos do app antigo. Um app que substitui outro não é instalado sozinho: precisa da própria atribuição.

Também é possível trocar o arquivo do pacote e o script de detecção no app existente. Nesse caso não há fase piloto.

Vem da versão 1.0? Leia antes [Novidades da versão 2.0](Novidades): as reinicializações automáticas que a versão 1.0 não conseguia fazer agora acontecem de verdade.

## O que o instalador faz

O `Install.ps1` funciona como uma transação. A versão instalada continua funcionando até que tudo esteja pronto.

| Etapa | O que acontece | Se falhar |
|---|---|---|
| 1. Conferir | Direitos de administrador, nenhuma outra instalação em andamento, SHA-256 de cada arquivo do pacote, versão do Windows, arquitetura, .NET Framework, espaço em disco, nenhuma versão mais nova instalada | Nada foi mudado. Código 1603, 1618, 1633, 1638 ou 1 |
| 2. Preparar | Os arquivos novos são copiados para uma pasta ao lado da instalação e conferidos de novo | Nada foi mudado |
| 3. Trocar | O caminho de volta é anotado, o serviço e os agentes param, os arquivos são trocados e o serviço é registrado | A versão anterior volta e é iniciada |
| 4. Confirmar | O novo serviço precisa iniciar e responder em até 90 segundos. Só então a nova versão e a entrada em *Configurações > Aplicativos* são registradas | A versão anterior volta e é iniciada |
| 5. Limpar | Os arquivos antigos são removidos e as imagens de identidade visual do pacote são copiadas | Só um aviso; a próxima instalação limpa |

**Quando a instalação é interrompida** na etapa 3 ou 4, por exemplo por falta de energia, a anotação do caminho de volta fica ao lado da instalação (`C:\Program Files\Jornada365\RebootManager.undo`). A próxima instalação primeiro traz a versão anterior de volta e depois recomeça. A [correção de saúde](Intune-Correcoes) e o `Repair.ps1` também a trazem de volta. Até lá, o Intune não detecta o app e o instala de novo.

O `State\state.json`, os logs e a política não são tocados. O serviço registra o evento 1800 (*Application updated from … to …; the cycle continues*). Adiamentos, prazos e o orçamento de exceções continuam, a menos que reinicializações automáticas da versão anterior tenham falhado no computador: nesse caso os lembretes recomeçam com todos os adiamentos e o aviso mínimo inteiro, e um segundo evento 1800 diz isso.

```powershell
# Só confere o pacote e este computador; nada é mudado
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1 -WhatIf
```

## Voltar a uma versão mais antiga

O `Install.ps1` se recusa a trocar uma versão mais nova (código 1638). Para voltar de propósito, use o pacote da versão mais antiga com `-AllowDowngrade`. Os pacotes da versão 1.0 não têm essa verificação. No Intune, use também o script de detecção da versão mais antiga, porque a detecção aceita a mesma versão ou uma mais nova. Todas as releases continuam na página [Releases](https://github.com/sesantanajr/Intune-RebootManager/releases).

Para parar as reinicializações automáticas sem mexer no software, defina `AuditMode = 1` ou `Enabled = 0` na política ([Estratégia de implantação](Estrategia-de-Implantacao)).

## Desinstalar

No Intune, use o comando de desinstalação do app. Em um único computador, use *Configurações > Aplicativos > Jornada 365 Reboot Manager* ou execute o script:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1 -RemoveAllData
```

Códigos de saída: 0 removido (ou não estava instalado), 1 falhou, 1602 o usuário recusou os direitos de administrador (`-Elevate`), 1618 outra instalação em andamento ou arquivos em uso. Um arquivo aberto por outro programa não segura o resto: o produto é removido, e o arquivo sai quando o script roda de novo.

| Item | Desinstalação | Com `-RemoveAllData` |
|---|---|---|
| Serviço, agentes, programas, atalho do menu Iniciar, entrada em *Configurações > Aplicativos*, chave do produto | Removidos | Removidos |
| Ciclo (`State`) e cache de imagens (`Cache`) | Removidos | Removidos |
| Identidade das notificações no registro dos usuários conectados | Removida | Removida |
| Logs, diagnósticos, `Assets` | **Mantidos** | Removidos |
| Origem de eventos `Jornada365-RebootManager` | Mantida | Removida |
| Chave de política `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` | **Mantida**: pertence ao Intune ou à Política de Grupo | Mantida |
| Logs na pasta do Intune Management Extension | Mantidos | Mantidos |

Usuários que não estão conectados durante a remoção ficam com uma entrada de registro sem uso, com o nome e o ícone das notificações (`HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager`).

Uma instalação posterior começa um ciclo novo, com a carência da primeira instalação. Se a política ainda estiver atribuída, ela volta a valer imediatamente.

## Reparar

O `Repair.ps1` traz a versão anterior de volta quando a última instalação foi interrompida. Nos outros casos, compara os arquivos instalados com a lista do pacote, restaura permissões, origem de eventos, serviço e ações de recuperação, e inicia o serviço. Um serviço que está em execução mas não responde é reiniciado. O ciclo é mantido.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Program Files\Jornada365\RebootManager\Scripts\Repair.ps1"
```

Códigos de saída: 0 o serviço funciona e responde, 1 falhou, 2 não instalado ou arquivos danificados (implante o app de novo), 1618 outra instalação em andamento ou arquivos em uso. A correção de saúde do Intune executa este script ([Intune: Correções](Intune-Correcoes)).

## Redefinir o ciclo

O `Reset-State.ps1` é para suporte. Ele para o serviço, move o ciclo para a pasta `Diagnostics` e inicia o serviço. O novo ciclo tem a carência da primeira instalação e o aviso mínimo; por isso, nunca causa uma reinicialização imediata ([Referência dos scripts](Referencia-dos-Scripts)).

## Remover o produto por completo

1. Remova a atribuição do perfil do Intune, ou desvincule a GPO, para que os valores de política desapareçam.
2. Desinstale o app; em dispositivos de laboratório, com `-RemoveAllData`.
3. Exclua o perfil e depois o ADMX importado no Intune, se não precisar mais deles.
4. Exclua as Correções e a política de conformidade, se você as criou.

O log de instalação e remoção é `J365-RebootManager-Install.log` ([Registros de log](Registros-de-Log)). Os testes de ponta a ponta cobrem instalação, atualização da versão 1.0, atualizações que falham ou são interrompidas, reparo e remoção em computadores Windows reais ([Testes e simulação](Testes-e-Simulacao)).
