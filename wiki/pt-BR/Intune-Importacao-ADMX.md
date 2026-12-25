# Intune: importação de ADMX

English: [Intune ADMX Import](Intune-ADMX-Import)

O Intune pode importar arquivos ADMX e ADML e entregar as políticas aos dispositivos como valores de registro. Esta página explica como importar os modelos do Reboot Manager, como passar dos modelos da versão 1.0 para os novos e quais limites do Intune importam aqui. A importação é um recurso em **prévia** do Microsoft Intune. Ela entrega só as configurações: o produto em si é um aplicativo à parte ([Intune: app Win32](Intune-App-Win32)).

## Arquivos

Estão na pasta `ADMX` do [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip) e em [`policies`](https://github.com/sesantanajr/Intune-RebootManager/tree/main/policies) no repositório.

| Arquivo | Tamanho | Observações |
|---|---|---|
| `Intune-RebootManager.admx` | 60 KB | 102 políticas de computador, namespace `Jornada365.Policies.RebootManager.V2`, prefixo `j365rm2` |
| `en-US\Intune-RebootManager.adml` | 119 KB | O único arquivo de idioma que o Intune aceita |
| `pt-BR\Intune-RebootManager.adml` | 126 KB | Só para Política de Grupo ([Implantação via Política de Grupo](Implantacao-via-Group-Policy)) |

No Intune, as configurações aparecem em inglês. O idioma dos lembretes não depende disso: segue a política `Language` ou o idioma de exibição do usuário.

## Importar

Com capturas de tela: passos 1 e 2 do [guia de implantação](Implantacao-no-Intune-Passo-a-Passo). Os nomes abaixo são os do portal em inglês.

1. No centro de administração do Intune, abra **Devices > Configuration > Import ADMX > Import**.
2. Envie `Intune-RebootManager.admx` e, como ADML do idioma padrão, `en-US\Intune-RebootManager.adml`.
3. Atualize a lista até o status ser **Available**.
4. Crie um perfil: **Policies > Create > New policy**, plataforma *Windows 10 and later*, tipo *Templates*, modelo *Imported Administrative templates*.
5. As configurações ficam em *Computer Configuration > Jornada 365 > Intune Reboot Manager 2*, em 13 categorias. Configure só o necessário: o resto fica no padrão, e o padrão só observa.
6. Atribua o perfil a um grupo de **dispositivos**, primeiro a um grupo piloto ([Estratégia de implantação](Estrategia-de-Implantacao)).

![ADMX importado com status Available](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/03-admx-imported-available.png)

*A imagem foi feita com os arquivos da versão 1.0.0. Em 25 de dezembro de 2026, os arquivos da versão 2.0.0 foram importados no mesmo tenant, ao lado dos antigos: os dois estão disponíveis, e um perfil foi criado a partir dos modelos novos e atribuído. A chegada dos valores a um dispositivo ainda não foi testada ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)): comece por um grupo piloto.*

## Não configurado, habilitado, desabilitado

| Estado | Efeito |
|---|---|
| Not configured | Nada é gravado. Vale o padrão do produto |
| Enabled | O valor escolhido é gravado |
| Disabled | Em uma configuração de liga/desliga, **grava 0**. *Enable Audit Mode* = Disabled grava `AuditMode` = 0 e **desliga** o modo de auditoria |

## Quais valores primeiro

| Fase | Valores |
|---|---|
| Observar (padrão) | Nenhum |
| Lembrar | `AuditMode` = 0, `ManagementMode` = 1 |
| Reiniciar automaticamente | `AuditMode` = 0, `ManagementMode` = 2 e `MandatoryRestart` = 1, os três |

Conjuntos completos de valores: [Perfis de referência](Perfis-de-Referencia). Os arquivos JSON e REG de `examples` os documentam; não são arquivos de importação do Intune.

## Vindo da versão 1.0

**Você não precisa fazer nada.** A versão 2.0 do aplicativo lê todos os valores da versão 1.0, então os modelos e perfis importados da versão 1.0 continuam funcionando. Os modelos novos só são necessários para a configuração nova (*Reopen Applications After Restart*) ou para os textos de ajuda corrigidos.

Os modelos novos têm namespace e categoria próprios (*Intune Reboot Manager 2*), então as duas versões podem estar no Intune ao mesmo tempo:

1. Importe os arquivos novos. Não exclua os antigos ainda.
2. Crie um perfil novo a partir de *Intune Reboot Manager 2* com os mesmos valores do antigo.
3. Atribua o perfil novo e remova a atribuição do antigo.
4. Confira alguns dispositivos ([abaixo](#conferir-um-dispositivo)). Depois exclua o perfil antigo e, em seguida, o ADMX antigo.

Os dois modelos gravam os mesmos valores de registro. Enquanto os dois perfis estiverem atribuídos com valores diferentes, há um conflito no Intune; mantenha os valores iguais ou a sobreposição curta. Se os valores sumirem por um momento, o produto volta aos padrões e só observa.

## Limites do Intune

Do artigo da Microsoft [Import custom ADMX and ADML administrative templates](https://learn.microsoft.com/intune/device-configuration/settings-catalog/import-custom-admx-templates), que é a referência para os valores atuais:

| Limite | Efeito aqui |
|---|---|
| No máximo 20 arquivos ADMX, de até 1 MB cada | Os arquivos estão muito abaixo |
| Um ADML para cada ADMX, só en-US | Os textos em português são para Política de Grupo |
| Sem `comboBox` | Os modelos não o usam; um teste garante isso |
| O mesmo namespace não pode ser importado duas vezes | Uma versão nova precisa de um namespace novo, ou os perfis e o ADMX antigos precisam ser excluídos antes. A partir da versão 2.0, o namespace contém a versão dos modelos |
| Alguns caminhos de registro são bloqueados | `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` não é um deles |
| Permissões | A função *Policy and Profile Manager*, ou uma função com os mesmos direitos |

## Conferir um dispositivo

Depois da sincronização do dispositivo, no PowerShell:

```powershell
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" validate-policy
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" effective-policy
```

O serviço passa a usar uma política alterada assim que ela fica dez segundos sem mudar, sem reiniciar o serviço nem o computador (evento 1102). Um valor inválido torna a política inteira inválida: os lembretes continuam com a última política válida, e nada reinicia automaticamente (evento 1101).

## Problemas

| Sintoma | Causa provável |
|---|---|
| A importação recusa o ADML | É o arquivo pt-BR. Use o `en-US` |
| A importação falha: namespace em uso | A mesma versão já foi importada. Exclua os perfis que a usam e depois o ADMX, ou mantenha como está |
| A política não chega ao dispositivo | O perfil não está atribuído, está atribuído a usuários em vez de dispositivos, ou o dispositivo não sincronizou |
| `Result: INVALID` | A ferramenta diz qual valor e por quê. Veja [Solução de problemas](Solucao-de-Problemas) |

Veja também: [Referência de políticas](Referencia-de-Politicas), [Referência do registro](Referencia-do-Registro), [Limitações conhecidas](Limitacoes-Conhecidas).
