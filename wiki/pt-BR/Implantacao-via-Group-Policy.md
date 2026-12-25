# Implantação via Política de Grupo

English: [Group Policy Deployment](Group-Policy-Deployment)

As mesmas 102 políticas funcionam com o Active Directory, e ali os textos também existem em português, que o Intune não aceita. Esta página trata dos modelos, do primeiro objeto de Política de Grupo e do que saber quando o Intune também está em uso. O produto em si é instalado separadamente.

## Arquivos

Eles estão na pasta `ADMX` do [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip) e em [`policies`](https://github.com/sesantanajr/Intune-RebootManager/tree/main/policies) no repositório.

| Arquivo | Copie para |
|---|---|
| `Intune-RebootManager.admx` | `PolicyDefinitions` |
| `en-US\Intune-RebootManager.adml` | `PolicyDefinitions\en-US` |
| `pt-BR\Intune-RebootManager.adml` | `PolicyDefinitions\pt-BR` |

`PolicyDefinitions` é o Repositório Central do seu domínio, `\\<domínio>\SYSVOL\<domínio>\Policies\PolicyDefinitions`. No PowerShell, a partir da pasta extraída:

```powershell
$store = "\\$env:USERDNSDOMAIN\SYSVOL\$env:USERDNSDOMAIN\Policies\PolicyDefinitions"
Copy-Item .\ADMX\* $store -Recurse -Force
```

Se o seu domínio não tem Repositório Central, não crie um só para isto: a [Microsoft descreve](https://learn.microsoft.com/troubleshoot/windows-client/group-policy/create-and-manage-central-store) o que mais precisa estar nele. Use `C:\Windows\PolicyDefinitions` no computador em que você edita as políticas; a mesma pasta serve ao `gpedit.msc` em um único computador de teste.

Os modelos não precisam de outros modelos. Eles têm namespace próprio (`Jornada365.Policies.RebootManager.V2`) e prefixo próprio (`j365rm2`). O Editor de Política de Grupo Local do Windows Server 2022, do Windows Server 2025 e do Windows 11 os abre nos dois idiomas sem nenhuma mensagem, e nos dois últimos as 102 políticas foram habilitadas no editor e gravaram os valores certos. O Repositório Central de um domínio não foi testado ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

## Criar o objeto de Política de Grupo

1. Crie um objeto e vincule-o a uma unidade organizacional com os **computadores** do grupo piloto. Todas as políticas são de computador.
2. Abra **Configuração do Computador > Políticas > Modelos Administrativos > Jornada 365 > Intune Reboot Manager 2**. São 13 categorias; o texto de cada política traz o valor de registro, o padrão e as dependências.
3. Comece com *Não configurado* em tudo: o produto então só observa. Quais políticas vêm depois: [Estratégia de implantação](Estrategia-de-Implantacao) e [Perfis de referência](Perfis-de-Referencia).
4. Instale o produto com a sua ferramenta de software, como SYSTEM: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File Install.ps1`, a partir da pasta completa do pacote ([Intune: app Win32](Intune-App-Win32) traz os requisitos e os códigos de saída).

*Desabilitado* não é *Não configurado*: em uma política de liga/desliga, ele grava 0. *Habilitar o Modo de Auditoria* = Desabilitado desliga o modo de auditoria.

## Conferir um computador

```powershell
gpupdate /target:computer
```

```powershell
& 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe' effective-policy
```

Use o `gpupdate` sem `/boot`: essa opção pode reiniciar o computador. O serviço passa a usar uma política alterada assim que ela fica dez segundos sem mudar. `gpresult /r /scope computer` mostra se o objeto chegou ao computador; a [Referência de políticas](Referencia-de-Politicas) e a [Referência do registro](Referencia-do-Registro) listam os valores.

## Atualizar os modelos da versão 1.0

Copie os arquivos novos sobre os antigos: os nomes são os mesmos. As configurações nos seus objetos de Política de Grupo permanecem, porque os valores de registro não mudaram. No editor, elas passam a ficar na categoria *Intune Reboot Manager 2*, e *Configurar o Prazo da Reinicialização* agora se chama *Configurar o Aviso Mínimo*, que é o que essa política sempre definiu. Isso não precisa ser feito antes de atualizar o produto ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)).

## Política de Grupo e Intune juntos

Os dois gravam na mesma chave, `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`, e o produto não sabe quem gravou um valor. Decida por um deles em cada computador. Uma mistura não foi testada.

## Se faltar alguma coisa

| Você vê | Motivo |
|---|---|
| Nenhum *Jornada 365* no editor | O arquivo ADMX não está na pasta que o editor usa. Com um Repositório Central, ele ignora a pasta local |
| Um erro sobre recurso ou cadeia de caracteres | O arquivo ADML não corresponde ao ADMX, ou está na pasta de idioma errada |
| Os valores não chegam ao computador | O objeto está vinculado a usuários em vez de computadores, ou filtrado |
| O modo continua *AuditOnly* | *Habilitar o Modo de Auditoria* precisa estar **Desabilitado** (*Não configurado* significa auditoria), e *Selecionar o Modo de Gerenciamento* não pode estar em *Somente auditoria* |
| O modo é *NotifyOnly*, mas você quer reinicializações automáticas | *Selecionar o Modo de Gerenciamento* precisa estar em *Impor (reiniciar no prazo)* e *Habilitar Reinicialização Obrigatória* precisa estar **Habilitado**. `RebootManager.Diagnostics.exe status` diz qual falta |
