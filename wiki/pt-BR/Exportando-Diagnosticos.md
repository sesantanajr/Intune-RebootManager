# Exportando diagnósticos

English: [Exporting Diagnostics](Exporting-Diagnostics)

O `Export-Diagnostics.ps1` reúne em um arquivo ZIP tudo o que o suporte precisa de um computador e troca os nomes por palavras neutras. Ele é instalado com o produto e não envia nada: você decide quem recebe o arquivo.

## Executar

Em um PowerShell elevado no computador (ou como SYSTEM, com a sua ferramenta remota):

```powershell
& 'C:\Program Files\Jornada365\RebootManager\Scripts\Export-Diagnostics.ps1'
```

| Parâmetro | Efeito |
|---|---|
| `-OutputDirectory <pasta>` | Pasta do arquivo ZIP. Padrão: `C:\ProgramData\Jornada365\RebootManager\Diagnostics` |
| `-NoAnonymize` | Mantém nomes e endereços. Só quando o seu processo de suporte exigir |

O script devolve o caminho do arquivo, `J365-RebootManager-Diagnostics-<data>-<hora>.zip`. Código de saída 0: concluído; 1: falhou, com o motivo. Uma parte que não pode ser lida não impede as outras: o arquivo dela diz o motivo.

Pelo Intune, sem tocar no computador: os logs do produto ficam na pasta do Intune Management Extension, então **Dispositivos > (dispositivo) > Coletar diagnóstico** os inclui. Essa coleta **não** é anonimizada.

## O que há no arquivo ZIP

| Arquivo | Conteúdo |
|---|---|
| `log-J365-RebootManager-*` | Os logs do serviço, dos lembretes, da política e da instalação, inclusive os arquivos antigos ([Registros de log](Registros-de-Log)) |
| `status.json` | O estado agora: o que o `Get-Status.ps1` mostra ([Status e relatórios](Status-e-Relatorios)) |
| `diagnostics-status.txt`, `diagnostics-validate-policy.txt`, `diagnostics-effective-policy.txt` | O que o `RebootManager.Diagnostics.exe` diz sobre o serviço e a política ([CLI de diagnóstico](CLI-de-Diagnostico)) |
| `policy.txt` | Todos os valores da chave de política, como estão no registro |
| `installation.txt` | Chaves de registro da instalação, configuração do serviço, arquivos danificados ou ausentes, versões, permissões das pastas |
| `state.json`, `state.json.bak` | O ciclo e a sua cópia anterior |
| `last-decision.json` | A última decisão em detalhes. Só com `DiagnosticMode = 1` |
| `events-product.txt` | Eventos do produto, 14 dias ([IDs de evento](IDs-de-Evento)) |
| `events-boot.txt` | Como o Windows iniciou e parou, 30 dias: eventos 12, 27, 41, 109, 1074, 6005, 6006 e 6008 ([Detecção de boot](Deteccao-de-Boot-e-Fast-Startup)) |
| `system.txt` | Versão do Windows, arquitetura, .NET Framework, última partida, hora da coleta |

Não são coletados: documentos, reuniões, títulos de janelas, capturas de tela, e-mail, dados do navegador, senhas ([Privacidade](Privacidade)).

## O que é trocado

| Original | Nos arquivos |
|---|---|
| Nome do computador | `<computer>` |
| Nome do domínio | `<domain>` |
| Nomes dos usuários deste computador (contas e pastas de perfil) | `<user>` |
| Endereços de e-mail | `<email>` |
| Endereços IPv4 | `<ipv4>` |
| Identificadores de segurança de usuários | `<user-sid>` |

**Leia os arquivos antes de enviá-los.** O script só conhece os nomes que o Windows conhece neste computador. Ele não reconhece o nome de uma pessoa, de um cliente ou de um servidor em um texto da sua política (`policy.txt`), um endereço IPv6 ou um nome com menos de três letras.

## Qual arquivo responde a qual pergunta

| Pergunta | Comece por |
|---|---|
| Por que o computador não foi reiniciado? | `diagnostics-status.txt`: diz em palavras o que impede a reinicialização. Depois, os eventos 1400, 1401 e 1602 |
| Por que o ciclo recomeçou, ou não? | Eventos 1010 e 1011 em `events-product.txt`, ao lado de `events-boot.txt` |
| Por que ninguém vê lembretes? | `log-J365-RebootManager-UI.log`; eventos 1202, 2100 e 2101 no log do serviço |
| Por que uma configuração não faz efeito? | `policy.txt` e `diagnostics-validate-policy.txt` |
| Por que a instalação falhou? | `log-J365-RebootManager-Install.log` e `installation.txt` |

Para um problema que você consegue repetir, ligue o `DiagnosticMode` antes e desligue depois: os logs passam a conter cada passo.

## Pedir ajuda

A página [Solução de problemas](Solucao-de-Problemas) traz as causas comuns. Se elas não ajudarem, abra uma [issue](https://github.com/sesantanajr/Intune-RebootManager/issues) com as poucas linhas que mostram o problema. As issues são públicas: não anexe o arquivo ZIP. Apague o arquivo quando ele não for mais necessário.
