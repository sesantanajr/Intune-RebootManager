# Intune: importação de ADMX

English: [Intune ADMX Import](Intune-ADMX-Import)

As 101 políticas do Reboot Manager são distribuídas como um modelo administrativo ADMX/ADML. Esta página explica como importá-lo no Microsoft Intune, quais são os limites do recurso de importação (que a Microsoft documenta como **prévia**), o que fazer para atualizar o modelo e como conferir se o dispositivo recebeu os valores. Importar o modelo não instala o produto; o app Win32 é implantado à parte (veja [Intune: app Win32](Intune-App-Win32)).

## Arquivos

| Arquivo | Uso |
|---|---|
| `policies/Intune-RebootManager.admx` | Definições das políticas (namespace `Jornada365.Policies.RebootManager`, prefixo `j365rm`). Autocontido: não depende de `Windows.admx` nem de outros namespaces. |
| `policies/en-US/Intune-RebootManager.adml` | Textos em inglês. **É o único ADML que o Intune aceita.** |
| `policies/pt-BR/Intune-RebootManager.adml` | Textos em português do Brasil, para **Group Policy**. O Intune não o aceita. |

O modelo tem 101 políticas, todas da classe **Machine** (Configuração do Computador), gravando em `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`. Como o caminho fica em `Software\Policies\<fornecedor>`, ele **é permitido** pela ingestão de ADMX do Windows; os caminhos `System`, `Software\Microsoft` e `Software\Policies\Microsoft` são bloqueados pela Microsoft e não são usados. Os arquivos têm menos de 1 MB cada e o modelo não usa `comboBox`, que o Intune não suporta.

## Limites da importação

Os limites abaixo vêm da documentação da Microsoft "Import custom ADMX and ADML administrative templates (preview)", consultada em dezembro de 2026. Confirme a documentação atual antes de planejar a implantação, pois o recurso está em prévia.

| Limite | Valor |
|---|---|
| Arquivos por importação | Até 20 |
| Tamanho por arquivo | Até 1 MB |
| ADML por ADMX | Um |
| Idioma do ADML | **Somente en-US** |
| Elemento `comboBox` | Não suportado |
| Caminhos de registro bloqueados | `System`, `Software\Microsoft`, `Software\Policies\Microsoft` |
| Reenvio do mesmo namespace | Falha enquanto o namespace estiver em uso; exclua a versão antiga (se nenhum perfil a usa) ou envie a nova com outro namespace |

Em consequência, o ADML pt-BR **não** deve ser enviado ao Intune. Os textos em português ficam disponíveis apenas no Group Policy (veja [Implantação via Group Policy](Implantacao-via-Group-Policy)).

## Importar

Passo a passo com capturas de tela: passos 1 e 2 do [Guia de implantação](Implantacao-no-Intune-Passo-a-Passo).

![ADMX importado com status Available](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/03-admx-imported-available.png)

1. No Intune, abra *Dispositivos > Configuração > Importar ADMX* (nome do menu conforme o README do projeto; o portal pode reorganizá-lo, por ser uma prévia).
2. Envie `ADMX\Intune-RebootManager.admx` e, junto, `ADMX\en-US\Intune-RebootManager.adml`, ambos do `Intune-RebootManager-<versão>-Intune-files.zip` da [versão mais recente](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) (no repositório, ficam em `policies/`). O passo a passo com capturas de tela está no [Guia de implantação](Implantacao-no-Intune-Passo-a-Passo).
3. Aguarde o status da importação ficar disponível. Se falhar, veja a mensagem e confira a tabela de limites acima.
4. Crie um perfil de configuração a partir do modelo importado, selecione as políticas desejadas, defina os valores e atribua a um grupo de **dispositivos**.

> **Desabilitado não é o mesmo que Não configurado.** Em uma política de liga/desliga, *Disabled* grava 0: por exemplo, *Enable Audit Mode* = Disabled grava `AuditMode` = 0 e **desliga** o modo de auditoria. *Not configured* não grava nada, e vale o padrão do produto.

> O Intune não tem uma lista de políticas "recomendadas" para este produto. Use um dos [Perfis de referência](Perfis-de-Referencia) como guia e configure só o que for necessário: tudo o que não é configurado usa o padrão do produto, que **apenas audita**.

## Quais valores configurar primeiro

Uma instalação sem nenhuma política já funciona em auditoria. O mínimo para evoluir em fases:

| Fase | Valores |
|---|---|
| Auditoria (padrão) | Nenhum. `AuditMode = 1`, `ManagementMode = 1`, `MandatoryRestart = 0`. |
| Piloto de notificação | `AuditMode = 0`, `ManagementMode = 1`, `MandatoryRestart = 0` (somente notificar). |
| Reinicialização automática | `AuditMode = 0`, `ManagementMode = 2` e `MandatoryRestart = 1`. Todas as três. |

Detalhes em [Modos de reinicialização](Modos-de-Reinicializacao) e [Estratégia de implantação](Estrategia-de-Implantacao).

## Atualizar o modelo

Quando uma nova versão do produto acrescentar políticas ou textos:

1. Se nenhum perfil usa o namespace atual, exclua o modelo antigo e importe o novo.
2. Caso contrário, o reenvio do mesmo namespace falha enquanto ele estiver em uso. Siga a documentação da Microsoft: remova a dependência (perfis) ou use outra versão do namespace. O namespace deste produto é fixo (`Jornada365.Policies.RebootManager`); alterá-lo exige gerar novos arquivos.
3. Valores já gravados no dispositivo continuam válidos enquanto o nome do valor não mudar. Valores desconhecidos são ignorados com um aviso no log `Policy`; um valor inválido torna a política inválida (veja abaixo).

## Conferir no dispositivo

Depois da sincronização do Intune, em um PowerShell elevado:

```powershell
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" validate-policy
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" effective-policy
```

* `validate-policy` imprime `Result: VALID` ou `Result: INVALID` e a lista de problemas.
* `effective-policy` mostra a política efetiva, depois da validação e dos padrões.
* Uma **política inválida nunca causa reinicialização automática**: o produto usa a última política válida conhecida (apenas para exibição) ou, se nunca houve uma, os padrões de auditoria, e registra o evento 1101. Veja [IDs de evento](IDs-de-Evento).

O serviço observa a chave `HKLM\SOFTWARE\Policies` e relê a política cerca de 3 segundos depois de uma mudança (evento 1102 no log `Policy`); você não precisa reiniciar o serviço. Se a observação falhar, a política é relida no intervalo de avaliação (`EvaluationInterval`, padrão 15 minutos). Veja [Referência do registro](Referencia-do-Registro) e [CLI de diagnóstico](CLI-de-Diagnostico).

## Problemas comuns

| Sintoma | Causa provável |
|---|---|
| A importação recusa o ADML | Foi enviado o ADML pt-BR. Envie o en-US. |
| Importação falha por tamanho | Um dos arquivos passa de 1 MB. Os arquivos do repositório têm menos de 1 MB; verifique se foram alterados. |
| O reenvio falha | O namespace está em uso por um perfil. Veja "Atualizar o modelo". |
| A política não aparece no dispositivo | Perfil não atribuído, dispositivo sem sincronizar ou atribuição a usuários em vez de dispositivos. |
| `INVALID` no validador | Veja o log `J365-RebootManager-Policy.log`. Veja [Solução de problemas](Solucao-de-Problemas). |

## Nota sobre testes

Os testes do repositório validam o XML dos arquivos ADMX/ADML (tamanho, namespace, classe, nomes únicos, referências de texto nos dois idiomas e ausência de `comboBox`), e os arquivos da 1.0.0 foram importados em um tenant real em 12/12/2026 (status *Available*). Como a importação de ADMX é uma prévia que a Microsoft pode mudar, valide a importação em um tenant ou grupo de teste antes da produção. Veja [Testes e simulação](Testes-e-Simulacao).

## Veja também

* [Referência de políticas](Referencia-de-Politicas)
* [Implantação via Group Policy](Implantacao-via-Group-Policy)
* [Perfis de referência](Perfis-de-Referencia)
