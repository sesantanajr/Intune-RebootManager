# Exportando diagnósticos

English: [Exporting Diagnostics](Exporting-Diagnostics)

O script `Export-Diagnostics.ps1` reúne em um único arquivo ZIP o que o suporte precisa para entender o comportamento do produto em um dispositivo: logs, status, política, configuração do serviço, eventos e estado do ciclo. Esta página descreve o conteúdo do pacote, a anonimização (ligada por padrão e com limites), como executar e como compartilhar com segurança. Nenhum conteúdo de documentos, reuniões ou janelas é coletado.

## Executar

Em um PowerShell elevado (administrador ou SYSTEM), no dispositivo afetado:

```powershell
& "$env:ProgramFiles\Jornada365\RebootManager\Scripts\Export-Diagnostics.ps1"
& "$env:ProgramFiles\Jornada365\RebootManager\Scripts\Export-Diagnostics.ps1" -OutputDirectory D:\Suporte
& "$env:ProgramFiles\Jornada365\RebootManager\Scripts\Export-Diagnostics.ps1" -NoAnonymize
```

| Parâmetro | Efeito |
|---|---|
| `-OutputDirectory <pasta>` | Pasta de saída. Padrão: `C:\ProgramData\Jornada365\RebootManager\Diagnostics`. |
| `-NoAnonymize` | Mantém nomes e endereços. Use só se o seu processo de suporte exigir. |

O script imprime o caminho do ZIP, nomeado `J365-RebootManager-Diagnostics-aaaaMMdd-HHmmss.zip`. Códigos de saída: `0` sucesso, `1` falha (por exemplo, sem permissão de administrador). Ele monta os arquivos em uma pasta temporária (`%TEMP%\J365RM-Diag-<guid>`), compacta e apaga a pasta temporária. O repositório não inclui um pacote pronto para executar a coleta remotamente pelo Intune; veja [Referência dos scripts](Referencia-dos-Scripts).

## O que o ZIP contém

| Arquivo | Conteúdo |
|---|---|
| `log-J365-RebootManager-*` | Cada arquivo de log do produto (`.log` e `.lo_` rotacionados) encontrado na pasta de logs do Intune e na pasta do produto, de até 20 MB cada. Veja [Registros de log](Registros-de-Log). |
| `status.json` | Resumo do `Get-Status.ps1`: instalação, serviço, status publicado e uptime do Windows. |
| `policy.txt` | Valores da chave de política (`HKLM\SOFTWARE\Policies\Jornada365\RebootManager`), ou "Key not present." |
| `product.txt` | Valores da chave do produto (`Version`, `InstallPath`, `InstalledUtc`, `ShortcutPath`). |
| `service.txt` | `sc qc` e `sc qfailure` do serviço `J365RebootManager` (início, conta, ações de recuperação). |
| `events-product.txt` | Eventos do Log de Eventos (origem `Jornada365-RebootManager`) dos últimos **14 dias**. |
| `events-boot.txt` | Eventos de boot do log Sistema dos últimos **30 dias**: IDs 6005, 6006, 6008, 1074, 27 (Kernel-Boot) e 41 (Kernel-Power). Esses são os eventos que o produto usa para classificar o boot ([Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)). |
| `state.json` | Estado persistido do ciclo (pasta `State`), se existir. Contém, além dos dados do ciclo, o nome do usuário da última ação (anonimizado por padrão). |
| `last-decision.json` | Última decisão do motor, se o arquivo existir (o serviço o grava quando `DiagnosticMode` está habilitado). |
| `diagnostics-status.txt` | Saída de `RebootManager.Diagnostics.exe status`. |
| `diagnostics-validate.txt` | Saída de `RebootManager.Diagnostics.exe validate-policy`. |
| `system.txt` | Sistema operacional, arquitetura, build, último boot do Windows, se foi anonimizado e a hora da coleta (UTC). |

O que **não** entra: conteúdo de documentos, áudio, vídeo, título de janelas, histórico de navegação, senhas, tokens e imagens de identidade visual. As imagens de identidade visual ficam apenas no disco.

## Anonimização

Por padrão, antes de gravar cada arquivo de texto, o script substitui:

| Item | Token |
|---|---|
| Endereços de e-mail | `<email>` |
| Endereços IPv4 | `<ipv4>` |
| SIDs de usuário de domínio ou local do formato `S-1-5-21-...` | `<user-sid>` |
| Nome do computador | `<computer>` |
| Nome do domínio (`USERDOMAIN`) | `<domain>` |
| Nomes de usuário (nomes das pastas em `C:\Users`, exceto `Public`, `Default`, `Default User` e `All Users`) | `<user>` |

Regras e limites:

* Só são substituídos nomes com **3 ou mais caracteres**, sem diferenciar maiúsculas de minúsculas.
* Nomes de usuário vêm das pastas existentes em `C:\Users`; um usuário cujo perfil já foi removido não é reconhecido.
* Endereços IPv6, nomes de servidores diferentes do computador e domínio atuais, nomes de exibição e outros dados pessoais no texto livre **não** são tratados. Revise o pacote antes de compartilhar.
* Com `-NoAnonymize` nada é substituído.

A anonimização é um mecanismo de redução de risco, não uma garantia: trate o ZIP como confidencial. Veja [Privacidade](Privacidade).

## Compartilhar com segurança

1. Abra o ZIP e confira os arquivos (são texto simples).
2. Envie por um canal aprovado pela sua organização; evite e-mail aberto.
3. Apague o ZIP do dispositivo depois de enviá-lo; ele permanece em `Diagnostics` até que alguém o remova.

## Quando usar

| Situação | Ação |
|---|---|
| Reinicialização que não ocorreu ou ocorreu cedo demais | Exporte e examine `events-product.txt`, `events-boot.txt`, `state.json` e os logs. |
| Política considerada inválida | `diagnostics-validate.txt` e `Policy.log`. |
| Notificação não exibida | Logs (eventos 1201 a 1204) e `service.txt`. |
| Abrir um chamado no projeto | Anexe o ZIP anonimizado, a versão do produto (`product.txt`) e a descrição do que era esperado. |

Para um diagnóstico mais detalhado, habilite temporariamente `DiagnosticMode` (força o nível Verbose e grava `last-decision.json`), reproduza o problema e exporte. Veja [Solução de problemas](Solucao-de-Problemas) e [Registros de log](Registros-de-Log).

## Veja também

* [Referência dos scripts](Referencia-dos-Scripts)
* [Status e relatórios](Status-e-Relatorios)
* [IDs de evento](IDs-de-Evento)
