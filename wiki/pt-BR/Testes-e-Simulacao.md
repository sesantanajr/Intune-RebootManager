# Testes e simulação

English: [Testing and Simulation](Testing-and-Simulation)

Esta página descreve os testes do repositório, o que cada camada comprova e o que **não** comprova, e as ferramentas para simular o comportamento sem reiniciar nenhum computador. Ela também orienta como testar em laboratório antes de um piloto. **Nenhum teste automatizado habilita a reinicialização automática ou reinicia um computador**, e nenhum comando desta página deve ser usado para isso.

## Aviso importante sobre o alcance dos testes

* **Testes estáticos e de XML não são testes funcionais em Windows.** Verificar a sintaxe de um script ou a estrutura de um ADMX não prova que o script funciona em um dispositivo nem que o Intune aceita o arquivo.
* **Validar o XML do ADMX/ADML não confirma a importação no Intune.** A importação de ADMX do Intune é um recurso em preview; teste-a no seu tenant.
* O arquivo `VALIDATION.md` registra, item a item, o que foi testado e com qual status (PASSED, FAILED, NOT TESTED, BLOCKED, PARTIALLY VALIDATED). O que ainda não foi validado (dispositivos reais com usuário conectado, reinício automático real, Windows de outros idiomas) aparece lá como NOT TESTED. Veja [Limitações conhecidas](Limitacoes-Conhecidas).
* A contagem de testes abaixo é uma contagem do **código-fonte**, não o resultado de uma execução.

## Camadas de teste

| Camada | Onde | O que verifica | Roda em |
|---|---|---|---|
| Testes unitários (xUnit) | `tests/RebootManager.Core.Tests` | Motor de decisão, calculadoras de prazo e adiamento, política e validação, estado, textos | Qualquer sistema com o SDK (o CI usa Windows) |
| Validação de ADMX e do repositório | `tests/ADMX/test_policies.py` | Consistência dos arquivos gerados (somente XML e arquivos) | Python 3, sem Windows |
| Pester estático | `tests/Pester/Scripts.Static.Tests.ps1` | Sintaxe, ASCII, ajuda, operadores, comandos proibidos nos scripts | Windows PowerShell 5.1 |
| Pester funcional | `tests/Pester/Scripts.Functional.Tests.ps1` | Módulo comum (anonimização, CMTrace, manifesto) e scripts em um computador **sem** o produto | Windows PowerShell 5.1 |
| Ponta a ponta (E2E) | `tests/E2E/Install.E2E.Tests.ps1` | Instalação real como serviço, política, scripts, reparo, diagnóstico, atualização, desinstalação | Somente um runner descartável |
| PSScriptAnalyzer | `PSScriptAnalyzerSettings.psd1` | Análise estática dos scripts | CI (Windows) |

### Testes unitários (xUnit)

O código-fonte tem 82 métodos `[Fact]` e `[Theory]`: 48 de motor (`EngineTests`), 14 diversos (`MiscTests`), 9 de política (`PolicyTests`), 7 de estado (`StateTests`) e 4 de localização (`LocalizationTests`). Executar:

```powershell
dotnet test tests/RebootManager.Core.Tests -c Release
```

### Validação de ADMX e do repositório

```bash
python3 -m unittest discover -s tests/ADMX -v
```

O cabeçalho do arquivo diz que a validação **não** prova a importação. Ela confere, entre outros itens: tamanho menor que 1 MB, namespace e prefixo, classe Machine e chave sob o fornecedor, nomes de valor únicos, categorias, referências do ADML em inglês e português, mesmos identificadores nos dois idiomas, ausência de `comboBox`, faixas, arquivos gerados atualizados, uso de cada valor pelo código, JSON dos exemplos válido, regras de conformidade compatíveis com o script de descoberta, scripts em ASCII e ausência de segredos e de arquivos `.intunewin`.

Os arquivos derivados também são conferidos com `python3 tools/generate.py --check`, e os links da wiki, com `python3 tools/check_links.py`.

### Pester (scripts)

Requer o Pester 5.7.1 e o Windows PowerShell 5.1.

* **Estático:** análise sintática, ASCII puro, ajuda com `.SYNOPSIS`, ausência de operadores exclusivos do PowerShell 7 e ausência de comandos proibidos (reinicialização, alterações de segurança, downloads, `AbortSystemShutdown`, `wuauserv`).
* **Funcional:** anonimização, formato CMTrace, verificação do manifesto (aceita pacote íntegro, rejeita adulteração e travessia de caminho) e scripts do Intune em um computador sem o produto (detecção, descoberta de conformidade e saúde).

### Ponta a ponta (E2E)

O E2E **instala um serviço de verdade**, então se recusa a rodar fora do CI: exige `GITHUB_ACTIONS=true` ou `RM_E2E_ALLOWED=1` (apenas em uma máquina virtual descartável de laboratório) e privilégios elevados. Ele usa somente a política padrão (auditoria) e o perfil NotificationOnly; **a reinicialização automática nunca é habilitada**. Cobre: instalação e início do serviço, detecção pelo script do Win32, permissões da pasta de estado, publicação de status, resposta pelo pipe, política NotificationOnly, política inválida mantendo o serviço sem reinicialização automática, saúde, descoberta de conformidade, reparo de serviço parado, diagnóstico anonimizado, reinstalação que mantém o ciclo, recusa de pacote adulterado e desinstalação que mantém a política.

## Integração contínua

O fluxo `.github/workflows/ci.yml` tem quatro trabalhos:

| Trabalho | Runner | Etapas principais |
|---|---|---|
| `static` | `ubuntu-24.04` | `generate.py --check`, testes do ADMX, `check_links.py` |
| `build-test` | `windows-2025` | Compilação com avisos como erros, xUnit, `Build.ps1`, `Build-IntunePackage.ps1` (sem `.intunewin`), PSScriptAnalyzer, Pester |
| `e2e` | `windows-2025` | Testes de ponta a ponta com política em auditoria e somente notificar |
| `screenshots` | `windows-2025` | Renderiza as 16 pré-visualizações (en-US e pt-BR, quatro estágios, claro e escuro) |

O CI ignora alterações que mexem apenas em `wiki/**` e `**/*.md`. O fluxo `release.yml` é manual, cria uma versão em rascunho com os `.intunewin` e pacotes x64 e arm64, o ADMX/ADML, os scripts do Intune e as somas SHA-256, no ambiente `release`; a publicação é um passo manual à parte.

## Simulação

O comando `simulate` executa o **motor de decisão real** em um relógio virtual com um dos [Perfis de referência](Perfis-de-Referencia). Não toca no registro, no serviço nem no Windows.

```powershell
RebootManager.Diagnostics.exe simulate --profile Balanced
RebootManager.Diagnostics.exe simulate --profile Strict --user Ignore --days 14
RebootManager.Diagnostics.exe simulate --profile Critical --uptime-hours 60 --json
```

Opções, valores padrão e comportamentos de usuário simulados (`AlwaysSnooze`, `Ignore`, `RestartAtFirstReminder`) estão em [CLI de diagnóstico](CLI-de-Diagnostico). Use a simulação para comparar perfis, para ver quando começam os avisos e a contagem final e para checar o efeito de mudanças nos valores. Ela simula um usuário e um dispositivo, **não** reproduz exceções do mundo real, vários usuários, janelas de manutenção do seu fuso ou o comportamento do Windows.

## Pré-visualização da interface

```powershell
RebootManager.Diagnostics.exe preview --stage FinalCountdown --lang pt-BR --theme Dark
RebootManager.Diagnostics.exe preview --stage Warning --screenshot "$env:TEMP\aviso.png"
```

Mostra a janela real com **dados de exemplo**, sem reiniciar nada. É a forma de revisar identidade visual e mensagens. Veja [Notificações](Notificacoes) e [Identidade visual](Identidade-Visual).

## Validar a política antes de implantar

```powershell
RebootManager.Diagnostics.exe validate-policy --file .\examples\Policies\Balanced.json
RebootManager.Diagnostics.exe validate-policy
RebootManager.Diagnostics.exe effective-policy
```

O primeiro valida um arquivo de exemplo; o segundo, a política do registro do computador; o terceiro mostra os valores efetivos. Os scripts `Test-Configuration.ps1` e `Get-Configuration.ps1 -Effective` fazem o mesmo. Veja [Referência dos scripts](Referencia-dos-Scripts).

## Roteiro de teste em laboratório

1. Use uma máquina virtual **descartável** com um snapshot. Não teste em um computador de produção.
2. Instale o pacote ([Intune: app Win32](Intune-App-Win32)) e confirme o serviço, o status e o `validate-policy`.
3. Teste com a política padrão (auditoria) e confira os eventos `[Audit]`.
4. Aplique NotificationOnly; verifique toast, janela, adiamento, agendamento e *Reiniciar agora* (**use apenas em uma VM descartável**: o botão reinicia o computador).
5. Teste política inválida (por exemplo, `MaximumUptimeHours` menor que `WarningThresholdHours`) e veja que nenhuma reinicialização automática ocorre.
6. Só depois, e somente na VM, habilite as três chaves com valores curtos (por exemplo, prazo de poucas horas) para observar a contagem final e a reinicialização. Reverta o snapshot ao terminar.
7. Teste atualização, reparo e desinstalação ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)).

## Veja também

* [Compilando o código](Compilando-o-Codigo)
* [Estratégia de implantação](Estrategia-de-Implantacao)
* [Solução de problemas](Solucao-de-Problemas)
