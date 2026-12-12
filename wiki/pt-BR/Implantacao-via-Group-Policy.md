# Implantação via Group Policy

English: [Group Policy Deployment](Group-Policy-Deployment)

Em ambientes com Active Directory, as mesmas 101 políticas podem ser configuradas por Group Policy, com os textos em português do Brasil ou em inglês. Esta página explica como instalar o modelo administrativo no Central Store, onde encontrar as políticas no editor, como combinar Group Policy com o app Win32 do Intune e o que muda em relação ao Intune. O Group Policy grava a mesma chave de registro usada pelo Intune, e o produto não diferencia a origem.

## Arquivos

Os arquivos estão na pasta `ADMX` do `Intune-RebootManager-<versão>-Intune-files.zip` da [versão mais recente](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) (`ADMX\`, `ADMX\en-US\`, `ADMX\pt-BR\`) ou em `policies\` no repositório.

| Arquivo | Destino |
|---|---|
| `policies/Intune-RebootManager.admx` | Raiz da pasta `PolicyDefinitions`. |
| `policies/en-US/Intune-RebootManager.adml` | Subpasta `en-US` de `PolicyDefinitions`. |
| `policies/pt-BR/Intune-RebootManager.adml` | Subpasta `pt-BR` de `PolicyDefinitions`. |

Diferentemente do Intune, o Group Policy usa o ADML da pasta do idioma do console de quem abre o editor: copie os dois arquivos ADML.

## Instalar no Central Store

O Central Store é a pasta `PolicyDefinitions` do SYSVOL do domínio. Para copiar:

```powershell
$dominio = $env:USERDNSDOMAIN
$destino = "\\$dominio\SYSVOL\$dominio\Policies\PolicyDefinitions"
Copy-Item .\policies\Intune-RebootManager.admx $destino
Copy-Item .\policies\en-US\Intune-RebootManager.adml "$destino\en-US"
Copy-Item .\policies\pt-BR\Intune-RebootManager.adml "$destino\pt-BR"
```

Se a pasta `PolicyDefinitions` ainda não existe no seu domínio, consulte "Create and manage the Central Store" na documentação da Microsoft. O comando acima copia apenas arquivos do produto; ele não altera os arquivos do Windows. Um ambiente sem Central Store pode usar a pasta local `C:\Windows\PolicyDefinitions` de uma estação de administração, com a mesma estrutura de subpastas.

O ADMX é **autocontido**: não depende de `Windows.admx` nem de outros namespaces. O namespace é `Jornada365.Policies.RebootManager` e o prefixo é `j365rm`.

## Onde estão as políticas

No Editor de Gerenciamento de Política de Grupo, abra um GPO e navegue até:

> **Configuração do Computador > Políticas > Modelos Administrativos > Jornada 365 > Intune Reboot Manager > *categoria***

Todas as políticas são da classe **Máquina**; não há políticas de usuário. As 13 categorias aparecem como subpastas (por exemplo, *Configurações Gerais*, *Gerenciamento de Uptime*, *Imposição de Reinicialização*, *Adiamento Progressivo*, *Notificações*, *Identidade Corporativa*, *Mensagens Personalizadas*, *Agendamento*, *Exceções*, *Experiência do Usuário*, *Integração com o Windows Update*, *Logs e Diagnóstico* e *Configurações Avançadas*). Veja a lista completa em [Referência de políticas](Referencia-de-Politicas).

No editor, a descrição de cada política (texto explicativo do ADML) traz o valor de registro, o padrão e as dependências.

## Passo a passo

1. Crie um GPO dedicado, por exemplo "Reboot Manager - Piloto", e vincule-o a uma OU de **computadores** do grupo piloto (ou use filtro de segurança).
2. Configure as políticas desejadas. Para começar, **não configure nada**: o padrão audita.
3. Instale o produto. O produto é instalado pelo `Install.ps1` do pacote gerado por `Build-IntunePackage.ps1` (o repositório não gera um instalador MSI). O repositório documenta a distribuição pelo app Win32 do Intune; para outra ferramenta, execute o mesmo script como SYSTEM com o pacote completo. Veja [Intune: app Win32](Intune-App-Win32) para o comando e os requisitos.
4. No dispositivo, atualize e confira:

```powershell
gpupdate /target:computer /force
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" validate-policy
```

> Use `gpupdate` **sem** `/boot`: esse parâmetro reinicia o computador quando alguma política aplicada exige.

5. Avance de fase conforme [Estratégia de implantação](Estrategia-de-Implantacao): auditoria, somente notificar e, só então, reinicialização automática, que exige **as três** chaves (`ManagementMode = 2`, `MandatoryRestart = 1`, `AuditMode = 0`).

## Group Policy e Intune juntos

| Cenário | Comportamento |
|---|---|
| Dispositivo híbrido com GPO e perfil do Intune configurando o mesmo valor | O produto lê **apenas o registro** da chave de políticas e não sabe qual mecanismo gravou o valor. A resolução do conflito entre as duas fontes é feita pelo Windows e pela sua configuração, não pelo produto, e não é documentada no repositório. |
| Mesmo valor em dois lugares | Evite. Escolha uma fonte única por valor e documente-a. |
| Política definida como **Desabilitada** | Em uma política de liga/desliga, grava 0. Exemplo: *Habilitar o Modo de Auditoria* = Desabilitada grava `AuditMode` = 0 e desliga a auditoria. |
| Valor configurado e depois removido | A política vira não configurada e o padrão do produto volta a valer (auditoria, para os valores de modo). |

O produto não implementa precedência própria entre Intune e Group Policy; ele só observa o registro (veja [Arquitetura](Arquitetura)). Teste o seu cenário híbrido antes da produção: o repositório não traz um teste de coexistência entre as duas fontes.

## Diferenças em relação ao Intune

* O ADML pt-BR funciona no Group Policy; no Intune só é aceito o en-US. Veja [Intune: importação de ADMX](Intune-Importacao-ADMX).
* A atualização do modelo é simples: substitua os arquivos no Central Store (não há o limite de reenvio de namespace).
* Os textos em pt-BR das políticas estão no ADML; as mensagens exibidas ao usuário pelo agente usam o idioma da política `Language` (`0` Auto, `1` en-US, `2` pt-BR), independentemente do idioma do editor.

## Atualizar o modelo

Substitua o ADMX e os ADML no Central Store e reabra o editor. As configurações já gravadas no GPO permanecem. Se uma versão nova remover ou renomear um valor, a política antiga deixa de aparecer no editor, mas o valor continua gravado no registro até o GPO ser editado; o produto ignora valores desconhecidos com um aviso. Veja [Atualização e desinstalação](Atualizacao-e-Desinstalacao).

## Verificação e solução de problemas

* `gpresult /r /scope computer` ou `gpresult /h relatorio.html` mostram se o GPO foi aplicado ao computador.
* Se o editor não mostra a categoria *Jornada 365*, confira se o ADMX está na raiz e o ADML na subpasta com o nome do idioma, e se não há outro `Intune-RebootManager.admx` em outra `PolicyDefinitions`.
* Se `validate-policy` indicar `INVALID`, veja o log `J365-RebootManager-Policy.log`. Veja [Solução de problemas](Solucao-de-Problemas).

## Veja também

* [Referência de políticas](Referencia-de-Politicas)
* [Referência do registro](Referencia-do-Registro)
* [Perfis de referência](Perfis-de-Referencia)
