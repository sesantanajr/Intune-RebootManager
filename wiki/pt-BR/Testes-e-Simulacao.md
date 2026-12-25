# Testes e simulação

English: [Testing and Simulation](Testing-and-Simulation)

Como experimentar uma configuração sem reiniciar nada, como testar em um computador de laboratório, e o que os testes automáticos do projeto provam e não provam.

## Experimentar uma configuração sem risco

```powershell
$cli = 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe'
& $cli simulate --profile Balanced --user AlwaysSnooze
& $cli preview --stage FinalCountdown --theme Dark
& $cli validate-policy --file .\minha-politica.json
```

| Comando | O que mostra |
|---|---|
| `simulate` | O que aconteceria em vários dias: lembretes, adiamentos, contagem, reinicialização. Usa as mesmas decisões do serviço em um relógio virtual, com um dos [perfis de referência](Perfis-de-Referencia) e um usuário que sempre adia, ignora ou reinicia logo |
| `preview` | A janela de lembrete real com dados de exemplo, em cada estágio, idioma e tema |
| `validate-policy` | Se os valores são válidos e combinam entre si |
| `effective-policy` | O que vale neste computador, inclusive os padrões |

Nenhum deles consegue reiniciar o computador, e nenhum exige administrador. Todas as opções: [CLI de diagnóstico](CLI-de-Diagnostico).

## Testar em um computador de laboratório

Use uma máquina virtual com snapshot, nunca um computador de produção.

1. **Instale sem política.** O `status` mostra `AuditOnly`: o produto observa.
2. **Atribua a política do jeito que fará depois**, pelo Intune ou por Política de Grupo, e confira com `effective-policy`.
3. **Encurte os tempos.** Por exemplo, `MaximumUptimeHours` = 4, `WarningThresholdHours` = 1, `FirstInstallGraceHours` = 0, `MinimumNoticeHours` = 0 e `SnoozeSequence` = `30,15`, no modo que só lembra. Com o aviso padrão, a reinicialização viria no mínimo quatro horas depois do passo 5.
4. **Olhe os lembretes:** notificação, janela, adiar, agendar. *Reiniciar agora* reinicia mesmo o computador.
5. **Depois habilite as reinicializações** com `AuditMode` = 0, `ManagementMode` = 2 e `MandatoryRestart` = 1, e espere a contagem. Deixe um documento sem salvar para ver o que significa a sua escolha de [`RestartBehavior`](Modos-de-Reinicializacao).
6. **Experimente o que dá errado:** um valor inválido, o serviço parado, uma apresentação durante o lembrete, suspender e retomar, um desligamento com a Inicialização Rápida, um segundo usuário.
7. **Atualize, repare e remova** o produto ([Atualização e desinstalação](Atualizacao-e-Desinstalacao)).

Os eventos 1200, 1201, 1300, 1501, 1600 e 1601 contam a história ([IDs de evento](IDs-de-Evento)). Os arquivos de `examples/Registry` gravam um perfil direto no registro de um computador de laboratório.

## Os testes automáticos

O GitHub os executa a cada alteração, e uma release publica exatamente o pacote que passou neles.

| Testes | O que provam |
|---|---|
| Testes unitários (mais de 500) | As decisões: prazos, adiamentos, exceções, novas tentativas, proteção contra ciclos de reinicialização, política, estado, reconhecimento de reinicializações em logs de eventos reais, as mensagens entre serviço e agente, a janela |
| Dias aleatórios | 400 computadores com políticas aleatórias vivem de 3 a 22 dias em um relógio virtual, com suspensão, quedas de energia, logons, cliques, atualizações, políticas novas, relógio errado e recusas do Windows. Depois de cada passo, a decisão é comparada com o que esta documentação promete, por exemplo aviso suficiente, contagem que dá para ver e nenhuma reinicialização antes do horário mostrado na tela |
| ADMX e repositório | Os dois idiomas têm os mesmos textos, nomes e faixas estão certos, os valores da versão 1.0 mantêm o significado, toda política é usada pelo código, arquivos gerados e links estão em dia |
| Scripts (Windows PowerShell 5.1) | Comportamento no PowerShell de 32 e de 64 bits, nenhum comando proibido, pacote alterado é recusado, PSScriptAnalyzer sem apontamentos |
| Ponta a ponta | O produto real no Windows Server 2022 e 2025 (x64) e no Windows 11 (ARM64): instalação como o Intune faz, política, scripts do Intune, lembrete na sessão de um usuário, serviço encerrado à força e serviço travado, arquivos danificados, atualização, volta à versão anterior depois de um erro ou de uma interrupção, pacote assinado, atualização a partir da versão 1.0.0 real, remoção |
| Imagens | A janela nos dois idiomas, nos dois temas e em cinco estágios |

Esses testes nunca habilitam a reinicialização automática. As reinicializações reais foram testadas à parte, em máquinas descartáveis ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

**O que eles não provam:** que o seu tenant do Intune aceita os arquivos ADMX, como se comportam as suas próprias configurações de notificações e de Foco, ou como os seus programas reagem a uma reinicialização. Para isso existem o computador de laboratório e o grupo piloto ([Estratégia de implantação](Estrategia-de-Implantacao), [Limitações conhecidas](Limitacoes-Conhecidas)).

## Executar os testes você mesmo

```powershell
.\build\Build.ps1                                # compila e executa os testes unitários
.\build\Build-IntunePackage.ps1
.\tests\Invoke-ScriptTests.ps1 -Suite Scripts
.\tests\Invoke-ScriptTests.ps1 -Suite Analyzer
python -m unittest discover -s tests/ADMX
```

Os testes de ponta a ponta (`-Suite E2E`) instalam o serviço e alteram a política do computador. Eles se recusam a rodar fora do GitHub, a menos que `RM_E2E_ALLOWED` valha 1. Faça isso só em uma máquina virtual descartável.
