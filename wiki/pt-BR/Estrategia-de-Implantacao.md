# Estratégia de implantação

English: [Rollout Strategy](Rollout-Strategy)

Esta página propõe um roteiro em fases para colocar o Reboot Manager em produção com risco mínimo: medir primeiro, avisar depois e só então reiniciar. O roteiro combina o que o repositório define (o padrão só audita; a reinicialização automática exige três chaves) com práticas de implantação em anéis. Os prazos entre as fases são **sugestões**: o repositório não impõe durações nem traz métricas de adoção.

## Princípios

* **Instalar não muda o comportamento.** Sem política, o produto apenas calcula prazos e registra logs, eventos e status; não notifica e não reinicia.
* **Três chaves para reiniciar.** A reinicialização automática exige `ManagementMode = 2`, `MandatoryRestart = 1` e `AuditMode = 0`. Veja [Modos de reinicialização](Modos-de-Reinicializacao).
* **Política inválida nunca reinicia.** Valide antes de atribuir.
* **Nunca cancela o Windows Update, o Intune ou o Configuration Manager**, e **nunca desativa o Fast Startup**.
* **Anéis pequenos primeiro.** Os erros de política aparecem em um grupo pequeno, não na frota inteira.
* Um administrador local pode parar o serviço ou alterar o registro: o produto não é inviolável. Veja [Modelo de segurança](Modelo-de-Seguranca).

## Fases

| Fase | Política | O usuário vê | Reinicia? | O que verificar para avançar |
|---|---|---|---|---|
| 0. Preparação | Nenhuma | Nada | Não | Pacote e política validados; piloto definido. |
| 1. Auditoria | Nenhuma (padrão) ou perfil Audit | Nada | Não | Serviço em execução, status publicado, distribuição de uptime. |
| 2. Notificação (piloto) | Perfil NotificationOnly | Lembretes e janela | Não | Texto, identidade visual e adiamentos funcionam; feedback dos usuários. |
| 3. Imposição (piloto) | Perfil Balanced, em um grupo pequeno | Lembretes e contagem final | Sim, no prazo | Nenhuma reinicialização inesperada; eventos 1600 e 1601 coerentes. |
| 4. Expansão | Balanced (ou Relaxed, Strict, Critical, SharedDevices) em anéis | Idem | Sim | Mesmos critérios; revisão semanal. |

Os perfis estão descritos em [Perfis de referência](Perfis-de-Referencia). A sequência auditoria, notificação e Balanced é a que o README do projeto sugere.

## Fase 0: preparação

1. Gere e teste o pacote em uma máquina de laboratório (veja [Compilando o código](Compilando-o-Codigo)). Use uma máquina virtual: o laboratório precisa de um dispositivo que possa ser reiniciado sem consequência.
2. Importe o ADMX no Intune ou instale-o no Central Store (veja [Intune: importação de ADMX](Intune-Importacao-ADMX) e [Implantação via Group Policy](Implantacao-via-Group-Policy)).
3. Defina a identidade visual e as mensagens (veja [Identidade visual](Identidade-Visual) e [Variáveis de mensagem](Variaveis-de-Mensagem)) e valide com o `preview`:
   `RebootManager.Diagnostics.exe preview --stage Warning --lang pt-BR`.
4. Valide o perfil escolhido: `RebootManager.Diagnostics.exe validate-policy --file <perfil.json>` e simule: `RebootManager.Diagnostics.exe simulate --profile Balanced --days 14`.
5. Escolha o grupo piloto, de preferência com usuários de TI e de áreas diferentes, e um canal de suporte. Planeje também os grupos de [dispositivos compartilhados](Dispositivos-Compartilhados), que merecem tratamento à parte.
6. Opcional: [Correções](Intune-Correcoes) e [Conformidade personalizada](Intune-Conformidade-Personalizada) para observar a frota.

## Fase 1: auditoria

* Implante o app Win32 ([Intune: app Win32](Intune-App-Win32)) no grupo piloto, **sem política** ou com o perfil Audit.
* Nada é mostrado e nada reinicia. Os marcos do ciclo são registrados com o prefixo `[Audit]` nos eventos 1200 e 1500.
* Verifique em cada dispositivo ou por relatório: o serviço está em execução, o status foi publicado e o `PolicyValid` é 1. Use `RebootManager.Diagnostics.exe status` e `Get-Status.ps1` ([CLI de diagnóstico](CLI-de-Diagnostico) e [Status e relatórios](Status-e-Relatorios)).
* Meça: quantos dispositivos já passam do limite de aviso e do prazo? Isso mostra o impacto que a imposição teria.
* Use [Exportando diagnósticos](Exportando-Diagnosticos) em qualquer dispositivo com comportamento estranho.

## Fase 2: notificação

* Atribua o perfil NotificationOnly (`AuditMode = 0`, `ManagementMode = 1`, `MandatoryRestart = 0`) ao grupo piloto.
* Os usuários passam a ver lembretes, podem adiar e reiniciar quando quiserem; **nenhum dispositivo reinicia automaticamente**.
* Verifique: os toasts e a janela aparecem (veja [Notificações](Notificacoes)); as exceções funcionam (apresentações, reuniões); a identidade visual está correta; os usuários entendem o texto.
* Ajuste mensagens, sequência de adiamento e janelas de manutenção antes de impor.

## Fase 3: imposição piloto

* Atribua Balanced (ou o perfil de sua escolha) a um **grupo pequeno** de usuários que concordaram com o piloto. Isso habilita as três chaves.
* Verifique durante pelo menos um ciclo completo (até o prazo), pelo menos: eventos 1501 (contagem iniciada), 1600 (reinicialização solicitada), 1601 (confirmada) e 1602 (falha); ausência de 1603 (proteção contra loop); suporte sem chamados de perda de dados.
* Observe também o evento 1202 (falha de notificação) e o 1204 (notificação ignorada).
* Para dados não salvos: o modo Mandatory/Graceful solicita fechar aplicativos; apenas `ForceAppsAfterCountdown` os força. Evite esse último em fases iniciais.

## Fase 4: expansão em anéis

1. Amplie para grupos maiores, mantendo um período de observação entre os anéis.
2. Use perfis diferentes por população (por exemplo Relaxed para quem precisa de mais folga, Strict ou Critical para sistemas com requisitos mais rigorosos).
3. Mantenha os dispositivos compartilhados em um grupo com o perfil SharedDevices.
4. Automatize a observação com Remediations de saúde e, se usar, Conformidade personalizada.

## Marcha à ré

| Necessidade | Ação | Efeito |
|---|---|---|
| Parar a imposição imediatamente | Defina `Enabled = 0` (política "Habilitar Reboot Manager" desabilitada) | O produto fica desativado: uma contagem em andamento é cancelada, nenhum agente é iniciado e nada é exibido nem reiniciado. |
| Voltar ao modo seguro | Remova a política ou defina `AuditMode = 1` | Volta a auditoria. Notificações e reinicializações param. |
| Voltar a só avisar | `ManagementMode = 1` ou `MandatoryRestart = 0` | Os lembretes continuam; nenhum reinício automático. |
| Remover o produto | Desinstalação do app Win32 | Veja [Atualização e desinstalação](Atualizacao-e-Desinstalacao). A política não é removida. |

A mudança da política é percebida pelo serviço em poucos segundos; um pedido de reinicialização automática ainda não enviado é cancelado se a política não permitir mais (evento 1502).

## Comunicação com os usuários

* Avise os usuários antes da fase 2: o que é o aviso, de onde vem, o que fazer, quem contatar. Use `SupportUrl`, `SupportEmail` ou `SupportPhone` ([Identidade visual](Identidade-Visual)).
* Explique que **fechar a janela não adia**, e que o botão *Reiniciar agora* (com confirmação) é a forma de escolher o momento.
* Informe que o desligamento com Fast Startup pode não ser aceito como reinicialização ([Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)).

## O que acompanhar continuamente

| Indicador | Fonte |
|---|---|
| Dispositivos em `Overdue` | `Compliance` no status; correção de dispositivos vencidos. |
| Políticas inválidas | `PolicyValid`; evento 1101. |
| Falhas de reinicialização | Eventos 1602 e 1603. |
| Falhas de notificação | Evento 1202. |
| Boot inconclusivo (reinicialização automática suspensa) | Evento 1900. |
| Serviço parado | Correção de saúde. |

Veja [IDs de evento](IDs-de-Evento) e [Solução de problemas](Solucao-de-Problemas).

## Veja também

* [Perfis de referência](Perfis-de-Referencia)
* [Limitações conhecidas](Limitacoes-Conhecidas)
* [Perguntas frequentes](Perguntas-Frequentes)
