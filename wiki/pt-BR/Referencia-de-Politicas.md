# Referência de políticas

English: [Policy Reference](Policy-Reference)

O Reboot Manager tem **101 políticas** em **13 categorias**, que gravam **114 valores de registro** em `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`. Todas são políticas de **computador** (classe Machine); não há políticas de usuário. Esta página é um resumo por categoria com o nome de cada política, o valor de registro, o padrão e a faixa de valores. A referência completa, com descrição, dependências e impacto de cada política, é gerada a partir do catálogo do projeto e fica no repositório: [Referência completa das políticas ADMX (pt-BR)](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/POLICY-REFERENCE.md) e [Policy Reference (en-US)](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/POLICY-REFERENCE.md).

## Como ler as tabelas

* **Política**: nome de exibição em português (como aparece no Group Policy) e, em código, o identificador da política no ADMX.
* **Valor de registro**: nome do valor em `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`. Uma política pode gravar mais de um valor. Veja [Referência do registro](Referencia-do-Registro).
* **Padrão**: o que vale quando a política **não está configurada**. Os padrões do produto só auditam: `AuditMode = 1`, `ManagementMode = 1` (somente notificar) e `MandatoryRestart = 0`.
* **Faixa ou valores**: limites numéricos ou, para enumerações, o significado de cada número. "0-1" indica uma política de habilitar/desabilitar. Valores fora da faixa tornam a política **inválida** (nunca causa reinicialização).
* **Tipo**: tipo do valor de registro (DWORD ou SZ).

## Como as políticas são avaliadas

1. O serviço relê a chave de políticas quando ela muda (cerca de 3 segundos depois) e a cada intervalo de avaliação (padrão 15 minutos).
2. Valores desconhecidos são ignorados com aviso; valores inválidos tornam a política inválida. Com política inválida, **nenhuma reinicialização automática** ocorre.
3. A reinicialização automática exige `ManagementMode = 2`, `MandatoryRestart = 1` e `AuditMode = 0`. Veja [Modos de reinicialização](Modos-de-Reinicializacao).

Valide com `RebootManager.Diagnostics.exe validate-policy` e veja a política efetiva com `effective-policy` ([CLI de diagnóstico](CLI-de-Diagnostico)).

## Categorias

| Categoria | Políticas | Páginas relacionadas |
|---|---|---|
| Configurações Gerais | 6 | [Modos de reinicialização](Modos-de-Reinicializacao), [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup) |
| Gerenciamento de Uptime | 6 | [Prazos e contagem final](Prazos-e-Contagem-Final) |
| Imposição de Reinicialização | 10 | [Modos de reinicialização](Modos-de-Reinicializacao) |
| Adiamento Progressivo | 8 | [Estratégias de adiamento](Estrategias-de-Adiamento) |
| Notificações | 9 | [Notificações](Notificacoes) |
| Identidade Corporativa | 15 | [Identidade visual](Identidade-Visual) |
| Mensagens Personalizadas | 10 | [Variáveis de mensagem](Variaveis-de-Mensagem) |
| Agendamento | 8 | [Janelas de manutenção](Janelas-de-Manutencao) |
| Exceções | 11 | [Exceções e adiamentos automáticos](Excecoes), [Dispositivos compartilhados](Dispositivos-Compartilhados) |
| Experiência do Usuário | 3 | [Notificações](Notificacoes), [Acessibilidade](Acessibilidade) |
| Integração com o Windows Update | 5 | [Integração com o Windows Update](Integracao-com-Windows-Update) |
| Logs e Diagnóstico | 7 | [Registros de log](Registros-de-Log), [Status e relatórios](Status-e-Relatorios) |
| Configurações Avançadas | 3 | [Arquitetura](Arquitetura) |

No Group Policy, o caminho é *Configuração do Computador > Políticas > Modelos Administrativos > Jornada 365 > Intune Reboot Manager > categoria*. Veja [Implantação via Group Policy](Implantacao-via-Group-Policy).

## Resumo por categoria

### Configurações Gerais

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Habilitar o Reboot Manager<br>`EnableRebootManager` | `Enabled` | DWORD | Habilitado (1) | 0-1 |
| Habilitar o Modo de Auditoria<br>`EnableAuditMode` | `AuditMode` | DWORD | Habilitado (1) | 0-1 |
| Selecionar o Modo de Gerenciamento<br>`ManagementMode` | `ManagementMode` | DWORD | Somente notificar (sem reinicialização automática) (1) | 0 = AuditOnly, 1 = NotifyOnly, 2 = Enforce |
| Configurar o Intervalo de Avaliação da Política<br>`EvaluationInterval` | `EvaluationIntervalMinutes` | DWORD | 15 | 5-240 |
| Configurar o Idioma da Aplicação<br>`ApplicationLanguage` | `Language` | DWORD | Automático (idioma de exibição do usuário) (0) | 0 = Auto, 1 = EnUs, 2 = PtBr |
| Configurar o Modo de Validação do Boot<br>`BootValidationMode` | `BootValidationMode` | DWORD | Somente boot completo (nova sessão de kernel) (0) | 0 = FullBootOnly, 1 = RestartOrFullShutdown, 2 = RestartOrShutdown |

### Gerenciamento de Uptime

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Configurar o Uptime Máximo<br>`MaximumUptime` | `MaximumUptimeHours` | DWORD | 168 | 4-8760 |
| Configurar o Limite do Aviso Inicial<br>`InitialWarningThreshold` | `WarningThresholdHours` | DWORD | 120 | 1-8760 |
| Configurar o Cálculo do Uptime<br>`UptimeCalculation` | `UptimeCalculation` | DWORD | Incluir suspensão e hibernação (0) | 0 = IncludeSleep, 1 = ExcludeSleep |
| Aceitar Desligamento Completo<br>`AcceptFullShutdown` | `AcceptFullShutdown` | DWORD | Habilitado (1) | 0-1 |
| Aceitar Desligamento Híbrido<br>`AcceptHybridShutdown` | `AcceptHybridShutdown` | DWORD | Desabilitado (0) | 0-1 |
| Configurar a Carência da Primeira Instalação<br>`FirstInstallationGracePeriod` | `FirstInstallGraceHours` | DWORD | 24 | 0-720 |

### Imposição de Reinicialização

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Habilitar Reinicialização Obrigatória<br>`EnableMandatoryRestart` | `MandatoryRestart` | DWORD | Desabilitado (0) | 0-1 |
| Configurar o Prazo da Reinicialização<br>`RestartDeadline` | `MinimumNoticeHours` | DWORD | 4 | 0-168 |
| Configurar a Contagem Regressiva Final<br>`FinalCountdown` | `FinalCountdownMinutes` | DWORD | 15 | 5-240 |
| Configurar o Comportamento da Reinicialização<br>`RestartBehavior` | `RestartBehavior` | DWORD | Mandatory (novas tentativas, apps podem bloquear) (1) | 0 = Graceful, 1 = Mandatory, 2 = ForceAppsAfterCountdown |
| Configurar o Comportamento Sem Usuário Conectado<br>`NoUserLoggedOnBehavior` | `NoUserBehavior` | DWORD | Reiniciar no prazo (0) | 0 = RestartAtDeadline, 1 = WaitForUser |
| Configurar o Comportamento de Dispositivo Vencido<br>`OverdueDeviceBehavior` | `OverdueBehavior` | DWORD | Aviso mínimo com adiamentos restantes (0) | 0 = GraceThenCountdown, 1 = FinalCountdownAfterGrace |
| Configurar a Carência Pós-Retorno<br>`PostResumeGracePeriod` | `PostResumeGraceMinutes` | DWORD | 30 | 5-1440 |
| Configurar a Carência Pós-Logon<br>`PostLogonGracePeriod` | `PostLogonGraceMinutes` | DWORD | 30 | 5-1440 |
| Configurar o Limite de Tentativas de Reinicialização<br>`RestartRetryLimit` | `RestartRetryLimit` | DWORD | 3 | 0-10 |
| Configurar o Intervalo Após Falha de Reinicialização<br>`RestartFailureCooldown` | `RestartRetryCooldownMinutes` | DWORD | 30 | 5-1440 |

### Adiamento Progressivo

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Habilitar Adiamento<br>`EnableSnooze` | `SnoozeEnabled` | DWORD | Habilitado (1) | 0-1 |
| Configurar a Estratégia de Adiamento<br>`SnoozeStrategy` | `SnoozeStrategy` | DWORD | Progressivo (0) | 0 = Progressive, 1 = Fixed, 2 = DeadlineOnly, 3 = NoSnooze, 4 = AuditOnly |
| Configurar a Sequência de Adiamentos<br>`SnoozeSequence` | `SnoozeSequence` | SZ | "480,240,120,60,30" | até 200 caracteres |
| Configurar o Máximo de Adiamentos<br>`MaximumSnoozes` | `MaximumSnoozes` | DWORD | 5 | 0-20 |
| Configurar a Duração Mínima do Adiamento<br>`MinimumSnoozeDuration` | `MinimumSnoozeMinutes` | DWORD | 15 | 5-240 |
| Permitir Adiamento Escolhido pelo Usuário<br>`AllowUserSelectedSnooze` | `AllowUserSelectedSnooze` | DWORD | Desabilitado (0) | 0-1 |
| Configurar o Comportamento de Notificação Ignorada<br>`IgnoredNotificationBehavior` | `IgnoredNotificationBehavior`<br>`IgnoredNotificationTimeoutMinutes` | DWORD<br>DWORD | Lembrar novamente (sem consumir adiamento) (0)<br>10 | 0 = RemindAgain, 1 = ConsumeSnooze<br>1-240 |
| Configurar o Intervalo de Repetição da Notificação<br>`NotificationRepeatInterval` | `NotificationRepeatMinutes` | DWORD | 30 | 5-1440 |

### Notificações

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Configurar o Modo de Notificação<br>`NotificationMode` | `NotificationMode` | DWORD | Toast com janela de contingência (3) | 0 = ToastOnly, 1 = DialogOnly, 2 = ToastAndDialog, 3 = ToastWithDialogFallback |
| Habilitar Notificações Toast<br>`EnableToastNotifications` | `ToastEnabled` | DWORD | Habilitado (1) | 0-1 |
| Habilitar Notificações WPF<br>`EnableWpfNotifications` | `DialogEnabled` | DWORD | Habilitado (1) | 0-1 |
| Configurar a Contingência do Toast<br>`ToastFallback` | `ToastFallback` | DWORD | Quando falhar ou as notificações estiverem desativadas (2) | 0 = None, 1 = OnFailure, 2 = OnFailureOrDisabled |
| Configurar a Posição da Notificação<br>`NotificationPosition` | `DialogPosition` | DWORD | Centro (0) | 0 = Center, 1 = BottomRight, 2 = TopRight |
| Configurar o Som da Notificação<br>`NotificationSound` | `NotificationSound` | DWORD | Padrão (0) | 0 = Default, 1 = Silent, 2 = Alarm |
| Configurar a Prioridade da Notificação<br>`NotificationPriority` | `NotificationPriority` | DWORD | Alta (1) | 0 = Normal, 1 = High, 2 = Urgent |
| Configurar o Comportamento da Janela<br>`WindowBehavior` | `WindowCloseBehavior` | DWORD | Fechar e lembrar depois (0) | 0 = CloseAndRemind, 1 = MinimizeToTray |
| Configurar a Visibilidade da Contagem Final<br>`FinalCountdownVisibility` | `FinalCountdownVisibility` | DWORD | Permitir minimizar (1) | 0 = AlwaysVisible, 1 = AllowMinimize, 2 = AllowCloseAndReopen |

### Identidade Corporativa

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Configurar o Nome da Empresa<br>`CompanyName` | `CompanyName` | SZ | vazio (texto ou imagem interna) | até 100 caracteres |
| Configurar o Nome do Departamento<br>`DepartmentName` | `DepartmentName` | SZ | vazio (texto ou imagem interna) | até 100 caracteres |
| Configurar o Nome de Exibição da Aplicação<br>`ApplicationDisplayName` | `ApplicationDisplayName` | SZ | "Reboot Manager" | até 64 caracteres |
| Configurar o Logo da Empresa<br>`CompanyLogo` | `LogoPath` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar o Banner Corporativo<br>`CorporateBanner` | `BannerPath` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar o Ícone da Notificação<br>`NotificationIcon` | `NotificationIconPath` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar a Cor Primária<br>`PrimaryColor` | `PrimaryColor` | SZ | "#0F6CBD" | até 7 caracteres |
| Configurar a Cor Secundária<br>`SecondaryColor` | `SecondaryColor` | SZ | "#0A3D73" | até 7 caracteres |
| Configurar as Cores de Status<br>`StatusColors` | `WarningColor`<br>`CriticalColor` | SZ<br>SZ | "#F7B500"<br>"#C42B1C" | até 7 caracteres<br>até 7 caracteres |
| Configurar o Tema<br>`Theme` | `ThemeMode` | DWORD | Sistema (0) | 0 = System, 1 = Light, 2 = Dark |
| Configurar a URL de Suporte Corporativo<br>`SupportUrl` | `SupportUrl` | SZ | vazio (texto ou imagem interna) | até 512 caracteres |
| Configurar o E-mail de Suporte<br>`SupportEmail` | `SupportEmail` | SZ | vazio (texto ou imagem interna) | até 254 caracteres |
| Configurar o Telefone de Suporte<br>`SupportPhone` | `SupportPhone` | SZ | vazio (texto ou imagem interna) | até 40 caracteres |
| Configurar Recursos Remotos de Identidade<br>`RemoteBrandingResources` | `AllowRemoteBranding`<br>`AllowedBrandingHosts` | DWORD<br>SZ | Desabilitado (0)<br>vazio (texto ou imagem interna) | 0-1<br>até 512 caracteres |
| Configurar o Hash dos Recursos de Identidade<br>`BrandingResourceHash` | `LogoSha256`<br>`BannerSha256`<br>`IconSha256` | SZ<br>SZ<br>SZ | vazio (texto ou imagem interna)<br>vazio (texto ou imagem interna)<br>vazio (texto ou imagem interna) | até 64 caracteres<br>até 64 caracteres<br>até 64 caracteres |

### Mensagens Personalizadas

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Configurar o Título da Notificação<br>`NotificationTitle` | `NotificationTitle`<br>`WindowTitle` | SZ<br>SZ | vazio (texto ou imagem interna)<br>vazio (texto ou imagem interna) | até 200 caracteres<br>até 200 caracteres |
| Configurar a Mensagem Inicial<br>`InitialMessage` | `InitialMessage` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar a Mensagem de Atenção<br>`WarningMessage` | `WarningMessage` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar a Mensagem Crítica<br>`CriticalMessage` | `CriticalMessage` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar a Mensagem da Contagem Final<br>`FinalCountdownMessage` | `FinalCountdownMessage` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar o Rodapé<br>`Footer` | `FooterMessage` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar o Texto do Botão Reiniciar<br>`RestartButtonText` | `RestartNowButtonText` | SZ | vazio (texto ou imagem interna) | até 40 caracteres |
| Configurar o Texto do Botão Adiar<br>`SnoozeButtonText` | `SnoozeButtonText` | SZ | vazio (texto ou imagem interna) | até 40 caracteres |
| Configurar o Texto do Botão Agendar<br>`SchedulingButtonText` | `ScheduleButtonText` | SZ | vazio (texto ou imagem interna) | até 40 caracteres |
| Configurar o Texto do Botão de Suporte<br>`SupportButtonText` | `SupportButtonText` | SZ | vazio (texto ou imagem interna) | até 40 caracteres |

### Agendamento

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Habilitar Janelas de Manutenção<br>`EnableMaintenanceWindows` | `MaintenanceWindowEnabled` | DWORD | Desabilitado (0) | 0-1 |
| Configurar os Dias Permitidos<br>`AllowedDays` | `AllowedDays` | SZ | "Mon,Tue,Wed,Thu,Fri,Sat,Sun" | até 40 caracteres |
| Configurar o Horário Inicial Permitido<br>`AllowedStartTime` | `MaintenanceStartTime` | SZ | "22:00" | até 5 caracteres |
| Configurar o Horário Final Permitido<br>`AllowedEndTime` | `MaintenanceEndTime` | SZ | "05:00" | até 5 caracteres |
| Configurar o Horário Ativo<br>`ActiveHours` | `ActiveHoursStart`<br>`ActiveHoursEnd` | DWORD<br>DWORD | 8<br>17 | 0-23<br>0-23 |
| Permitir Reinicialização Agendada pelo Usuário<br>`AllowUserScheduledRestart` | `AllowUserScheduledRestart` | DWORD | Habilitado (1) | 0-1 |
| Configurar a Precedência do Prazo<br>`DeadlinePrecedence` | `DeadlinePrecedence` | DWORD | O prazo prevalece (0) | 0 = DeadlineWins, 1 = WindowsAndExceptionsFirst |
| Configurar o Comportamento no Fim de Semana<br>`WeekendBehavior` | `WeekendBehavior` | DWORD | Normal (0) | 0 = Normal, 1 = PauseReminders |

### Exceções

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Adiar Durante Apresentação<br>`DeferDuringPresentation` | `DeferDuringPresentation` | DWORD | Habilitado (1) | 0-1 |
| Adiar Durante Aplicativos em Tela Cheia<br>`DeferDuringFullScreen` | `DeferDuringFullScreen` | DWORD | Desabilitado (0) | 0-1 |
| Adiar Durante Reuniões Ativas<br>`DeferDuringMeetings` | `DeferDuringMeetings` | DWORD | Habilitado (1) | 0-1 |
| Adiar Durante Sessões de Área de Trabalho Remota<br>`DeferDuringRemoteDesktop` | `DeferDuringRdp` | DWORD | Desabilitado (0) | 0-1 |
| Adiar Quando em Bateria<br>`DeferOnBattery` | `DeferOnBattery` | DWORD | Desabilitado (0) | 0-1 |
| Configurar o Nível Mínimo de Bateria<br>`MinimumBatteryLevel` | `MinimumBatteryPercent` | DWORD | 20 | 0-100 |
| Adiar Durante Aplicativos Críticos<br>`DeferDuringCriticalApplications` | `DeferDuringCriticalApps` | DWORD | Desabilitado (0) | 0-1 |
| Configurar a Lista de Processos Excluídos<br>`ProcessExclusionList` | `CriticalProcesses` | SZ | vazio (texto ou imagem interna) | até 1024 caracteres |
| Configurar a Duração Máxima de Exceção<br>`MaximumExceptionDuration` | `MaximumExceptionMinutes` | DWORD | 120 | 0-1440 |
| Configurar o Comportamento com Sessão Bloqueada<br>`LockedSessionBehavior` | `LockedSessionBehavior` | DWORD | Adiar enquanto bloqueada (1) | 0 = ContinueCountdown, 1 = DeferWhileLocked |
| Configurar o Comportamento em Dispositivo Compartilhado<br>`SharedDeviceBehavior` | `SharedDeviceBehavior` | DWORD | Notificar todas as sessões (0) | 0 = NotifyAllSessions, 1 = NotifyConsoleOnly, 2 = DeferWhileMultipleUsers |

### Experiência do Usuário

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Configurar o Conteúdo da Janela<br>`DialogContent` | `ShowCompanyName`<br>`ShowUptime`<br>`ShowDeadline`<br>`ShowRemainingSnoozes`<br>`ShowSupportLink`<br>`ShowProgressBar` | DWORD<br>DWORD<br>DWORD<br>DWORD<br>DWORD<br>DWORD | Habilitado (1)<br>Habilitado (1)<br>Habilitado (1)<br>Habilitado (1)<br>Habilitado (1)<br>Habilitado (1) | 0-1<br>0-1<br>0-1<br>0-1<br>0-1<br>0-1 |
| Exigir Confirmação do Reiniciar Agora<br>`RestartConfirmation` | `ConfirmRestartNow` | DWORD | Habilitado (1) | 0-1 |
| Restaurar o Agente de Notificação Automaticamente<br>`UiAutoRestore` | `UiAutoRestore` | DWORD | Habilitado (1) | 0-1 |

### Integração com o Windows Update

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Detectar Reinicialização Pendente do Windows Update<br>`DetectPendingRestart` | `DetectPendingRestart` | DWORD | Habilitado (1) | 0-1 |
| Coordenar com Solicitações de Reinicialização Existentes<br>`CoordinateRestartRequests` | `CoordinateRestartRequests` | DWORD | Habilitado (1) | 0-1 |
| Configurar a Notificação de Reinicialização Pendente<br>`PendingRestartNotification` | `PendingRestartNotification` | DWORD | Manter o ciclo de uptime (0) | 0 = KeepUptimeCycle, 1 = AdvanceCycle |
| Configurar o Prazo da Reinicialização Pendente<br>`PendingRestartDeadline` | `PendingRestartDeadlineHours` | DWORD | 72 | 1-720 |
| Evitar Notificações de Reinicialização Duplicadas<br>`PreventDuplicateNotifications` | `PreventDuplicateNotifications` | DWORD | Habilitado (1) | 0-1 |

### Logs e Diagnóstico

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Configurar o Nível de Log<br>`LogLevel` | `LogLevel` | DWORD | Informação (2) | 0 = Error, 1 = Warning, 2 = Information, 3 = Verbose |
| Configurar o Local dos Logs<br>`LogLocation` | `LogLocation` | DWORD | Pasta de logs do Intune com contingência (0) | 0 = IntuneLogsWithFallback, 1 = ProductFolder |
| Configurar a Retenção dos Logs<br>`LogRetention` | `LogRetentionDays` | DWORD | 30 | 1-365 |
| Configurar o Tamanho Máximo do Log<br>`MaximumLogSize` | `MaxLogSizeMB` | DWORD | 5 | 1-100 |
| Habilitar o Log de Eventos do Windows<br>`EnableEventLog` | `EventLogEnabled` | DWORD | Habilitado (1) | 0-1 |
| Habilitar o Modo de Diagnóstico<br>`EnableDiagnosticMode` | `DiagnosticMode` | DWORD | Desabilitado (0) | 0-1 |
| Habilitar o Relatório Local de Conformidade<br>`LocalComplianceReporting` | `ComplianceReporting` | DWORD | Habilitado (1) | 0-1 |

### Configurações Avançadas

| Política | Valor de registro | Tipo | Padrão | Faixa ou valores |
|---|---|---|---|---|
| Configurar os Limites dos Estágios Visuais<br>`StageThresholds` | `WarningStageHours`<br>`CriticalStageHours` | DWORD<br>DWORD | 24<br>4 | 1-168<br>1-48 |
| Configurar a Tolerância do Horário de Boot<br>`BootTimeTolerance` | `BootTimeToleranceSeconds` | DWORD | 120 | 30-900 |
| Configurar o Limite de Requisições IPC<br>`IpcRateLimit` | `IpcMaxRequestsPerMinute` | DWORD | 60 | 10-600 |

## Observações

* Os [Perfis de referência](Perfis-de-Referencia) mostram combinações prontas dos valores mais usados.
* Para importar o modelo no Intune, veja [Intune: importação de ADMX](Intune-Importacao-ADMX).
* Os textos desta página vêm do catálogo `tools/policy_catalog.py`; se encontrar diferença entre esta página e o ADML ou a referência completa, considere a referência completa e o ADML do repositório como a fonte.

## Veja também

* [Referência do registro](Referencia-do-Registro)
* [Estratégia de implantação](Estrategia-de-Implantacao)
