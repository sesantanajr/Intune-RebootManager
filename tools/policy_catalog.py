"""
Single source of truth for every Intune-RebootManager policy.

tools/generate.py reads this module and writes:
  - policies/Intune-RebootManager.admx, policies/en-US|pt-BR/Intune-RebootManager.adml
  - src/RebootManager.Core/Policy/PolicyCatalog.g.cs and ReferenceProfiles.g.cs
  - docs/en-US|pt-BR/POLICY-REFERENCE.md, docs/TRACEABILITY.md/.csv
  - examples/Policies/*.json and examples/Registry/*.reg

Each policy writes values under HKLM\\SOFTWARE\\Policies\\Jornada365\\RebootManager.
Every value name listed here must be read by PolicyLoader and consumed by the engine,
service or UI: tests/ADMX/test_policies.py enforces it. The same tests keep the values of version 1.0
unchanged (tests/ADMX/registry-values-1.0.json), so that a deployed policy keeps its meaning.
"""

REGISTRY_KEY = r"SOFTWARE\Policies\Jornada365\RebootManager"
REVISION = "2.0"  # major.minor of the product version (Directory.Build.props)
MAJOR = REVISION.split(".")[0]
# Intune refuses an ADMX whose namespace was already imported: a namespace per major version allows importing the new file
# while the profiles of the previous one are still assigned.
NAMESPACE = "Jornada365.Policies.RebootManager.V" + MAJOR
PREFIX = "j365rm" + MAJOR

CATEGORIES = [
    # id, parent, en, pt
    ("Cat_Jornada365", None, "Jornada 365", "Jornada 365"),
    ("Cat_RebootManager", "Cat_Jornada365", "Intune Reboot Manager " + MAJOR, "Intune Reboot Manager " + MAJOR),
    ("Cat_General", "Cat_RebootManager", "General Settings", "Configurações Gerais"),
    ("Cat_Uptime", "Cat_RebootManager", "Uptime Management", "Gerenciamento de Uptime"),
    ("Cat_Enforcement", "Cat_RebootManager", "Restart Enforcement", "Imposição de Reinicialização"),
    ("Cat_Snooze", "Cat_RebootManager", "Progressive Snooze", "Adiamento Progressivo"),
    ("Cat_Notifications", "Cat_RebootManager", "Notifications", "Notificações"),
    ("Cat_Branding", "Cat_RebootManager", "Corporate Branding", "Identidade Corporativa"),
    ("Cat_Messages", "Cat_RebootManager", "Custom Messages", "Mensagens Personalizadas"),
    ("Cat_Scheduling", "Cat_RebootManager", "Scheduling", "Agendamento"),
    ("Cat_Exceptions", "Cat_RebootManager", "Exceptions", "Exceções"),
    ("Cat_UX", "Cat_RebootManager", "User Experience", "Experiência do Usuário"),
    ("Cat_WindowsUpdate", "Cat_RebootManager", "Windows Update Integration", "Integração com o Windows Update"),
    ("Cat_Logging", "Cat_RebootManager", "Logging and Diagnostics", "Logs e Diagnóstico"),
    ("Cat_Advanced", "Cat_RebootManager", "Advanced Settings", "Configurações Avançadas"),
]

# First product version that knows the policy -> text (en, pt).
SUPPORTED = {
    v: ("Windows 10 version 1809 or later and Windows 11; Intune-RebootManager %s or later" % v,
        "Windows 10 versão 1809 ou posterior e Windows 11; Intune-RebootManager %s ou posterior" % v)
    for v in ("1.0", "2.0")
}

POLICIES = []


def boolean(name, cat, value, default, title, summary, enabled, disabled, impact=("", ""), deps=("", ""), consumer="", since="1.0"):
    """A policy that writes REG_DWORD 1 (enabled) or 0 (disabled) to `value`."""
    POLICIES.append(dict(name=name, cat=cat, kind="bool", value=value, default=int(default), title=title,
                         summary=summary, enabled=enabled, disabled=disabled, unset=None, impact=impact, deps=deps,
                         consumer=consumer, since=since, elements=[]))


def elements(name, cat, title, summary, elems, impact=("", ""), deps=("", ""), enabled=None, unset=None, consumer="", since="1.0"):
    """A policy whose values are written by its elements. Disabled or not configured = defaults, or what `unset` says."""
    POLICIES.append(dict(name=name, cat=cat, kind="elements", value=None, default=None, title=title,
                         summary=summary, enabled=enabled, disabled=None, unset=unset, impact=impact, deps=deps,
                         consumer=consumer, since=since, elements=elems))


def dec(value, default, lo, hi, label, unit=("", "")):
    return dict(type="decimal", value=value, default=default, min=lo, max=hi, label=label, unit=unit)


def text(value, default, maxlen, label, fmt=("", "")):
    return dict(type="text", value=value, default=default, maxLength=maxlen, label=label, fmt=fmt)


def enum(value, default, items, label):
    """items: list of (code, value, (en, pt))."""
    return dict(type="enum", value=value, default=default, items=items, label=label)


def check(value, default, label):
    return dict(type="boolean", value=value, default=int(default), label=label)


# ---------------------------------------------------------------- General Settings
boolean("EnableRebootManager", "Cat_General", "Enabled", 1,
        ("Enable Reboot Manager", "Habilitar o Reboot Manager"),
        ("Turns the whole solution on or off. The service keeps running so that it can react when the policy changes, but no cycle is evaluated while the solution is disabled.",
         "Liga ou desliga a solução inteira. O serviço continua em execução para reagir quando a política mudar, mas nenhum ciclo é avaliado enquanto a solução estiver desabilitada."),
        ("The service monitors uptime and applies the other policies.",
         "O serviço monitora o uptime e aplica as demais políticas."),
        ("The engine enters the Disabled state: no notifications, no countdown and no restart. Any countdown in progress is cancelled and the notification agents close.",
         "O motor entra no estado Disabled: sem notificações, sem contagem regressiva e sem reinicialização. Uma contagem em andamento é cancelada e os agentes de notificação são fechados."),
        impact=("Disabling it is the emergency stop for the whole fleet.", "Desabilitar é a parada de emergência para toda a frota."),
        consumer="PolicySettings.Enabled -> RebootEngine.ResolveMode")

boolean("EnableAuditMode", "Cat_General", "AuditMode", 1,
        ("Enable Audit Mode", "Habilitar o Modo de Auditoria"),
        ("Safety switch used during pilots. In audit mode the engine calculates every deadline and writes logs, events and the compliance status, but it never shows notifications and never restarts the device. Audit mode wins over every other enforcement setting.",
         "Chave de segurança para pilotos. No modo de auditoria o motor calcula todos os prazos e grava logs, eventos e o status de conformidade, mas nunca exibe notificações e nunca reinicia o dispositivo. O modo de auditoria prevalece sobre todas as outras configurações de imposição."),
        ("Audit only: nothing is shown to the user and nothing is restarted.",
         "Somente auditoria: nada é exibido ao usuário e nada é reiniciado."),
        ("Management Mode, Enable Mandatory Restart and the other policies decide the behavior.",
         "O Modo de Gerenciamento, Habilitar Reinicialização Obrigatória e as demais políticas definem o comportamento."),
        impact=("A fresh installation starts in audit mode. Disable it explicitly to leave the pilot phase.",
                "Uma instalação nova começa em auditoria. Desabilite explicitamente para sair da fase piloto."),
        consumer="PolicySettings.AuditMode -> RebootEngine.ResolveMode")

elements("ManagementMode", "Cat_General",
         ("Select Management Mode", "Selecionar o Modo de Gerenciamento"),
         ("Selects what the solution may do when a device exceeds the limits. Automatic restarts require three conditions at the same time: Management Mode = Enforce, Enable Mandatory Restart = Enabled and Enable Audit Mode = Disabled. This interlock prevents a single misconfigured setting from restarting a fleet.",
          "Seleciona o que a solução pode fazer quando um dispositivo ultrapassa os limites. A reinicialização automática exige três condições ao mesmo tempo: Modo de Gerenciamento = Enforce, Habilitar Reinicialização Obrigatória = Habilitada e Modo de Auditoria = Desabilitado. Essa trava impede que uma única configuração errada reinicie a frota."),
         [enum("ManagementMode", 1, [("AuditOnly", 0, ("Audit only (log, no notifications)", "Somente auditoria (logs, sem notificações)")),
                                      ("NotifyOnly", 1, ("Notify only (no automatic restart)", "Somente notificar (sem reinicialização automática)")),
                                      ("Enforce", 2, ("Enforce (restart at the deadline)", "Impor (reiniciar no prazo)"))],
               ("Mode:", "Modo:"))],
         impact=("Enforce without Enable Mandatory Restart behaves like Notify only and the diagnostics report the inconsistency.",
                 "Enforce sem Habilitar Reinicialização Obrigatória se comporta como Somente notificar e o diagnóstico informa a inconsistência."),
         deps=("Enable Audit Mode must be disabled; Enable Mandatory Restart must be enabled for automatic restarts.",
               "O Modo de Auditoria precisa estar desabilitado; Habilitar Reinicialização Obrigatória precisa estar habilitada para reiniciar automaticamente."),
         consumer="PolicySettings.ManagementMode -> RebootEngine.ResolveMode")

elements("EvaluationInterval", "Cat_General",
         ("Configure Policy Evaluation Interval", "Configurar o Intervalo de Avaliação da Política"),
         ("Maximum interval between two evaluations of the cycle. The service also evaluates immediately on boot, logon, unlock, resume, policy change and user action, and schedules a wake-up for the next known deadline, so this value is only an upper bound.",
          "Intervalo máximo entre duas avaliações do ciclo. O serviço também avalia imediatamente no boot, logon, desbloqueio, retorno de suspensão, mudança de política e ação do usuário, e agenda um despertar para o próximo prazo conhecido; este valor é apenas um limite superior."),
         [dec("EvaluationIntervalMinutes", 15, 5, 240, ("Interval (minutes):", "Intervalo (minutos):"))],
         impact=("Lower values only increase precision of log entries; deadlines are already scheduled exactly.",
                 "Valores menores só aumentam a precisão dos registros; os prazos já são agendados com exatidão."),
         consumer="PolicySettings.EvaluationIntervalMinutes -> RebootWorker")

elements("ApplicationLanguage", "Cat_General",
         ("Configure Application Language", "Configurar o Idioma da Aplicação"),
         ("Language of the built-in texts of the dialog and the toast notifications. Custom messages are shown exactly as configured.",
          "Idioma dos textos internos da janela e das notificações. As mensagens personalizadas são exibidas exatamente como configuradas."),
         [enum("Language", 0, [("Auto", 0, ("Automatic (user display language)", "Automático (idioma de exibição do usuário)")),
                                ("EnUs", 1, ("English (United States)", "Inglês (Estados Unidos)")),
                                ("PtBr", 2, ("Portuguese (Brazil)", "Português (Brasil)"))],
               ("Language:", "Idioma:"))],
         consumer="PolicySettings.Language -> UiText, ReminderText")

elements("BootValidationMode", "Cat_General",
         ("Configure Boot Validation Mode", "Configurar o Modo de Validação do Boot"),
         ("Defines which kind of start satisfies the policy and starts a new cycle. FullBootOnly and RestartOrFullShutdown do the same and both exist only for compatibility: they require a new kernel session (restart, or shutdown with Fast Startup off followed by a cold boot). RestartOrShutdown also accepts a Fast Startup (hybrid) boot, detected through the Kernel-Boot event 27. Sleep, hibernation, logoff, lock and user switching never satisfy the policy.",
          "Define qual tipo de inicialização satisfaz a política e inicia um novo ciclo. FullBootOnly e RestartOrFullShutdown fazem o mesmo e os dois existem apenas por compatibilidade: exigem uma nova sessão de kernel (reinicialização, ou desligamento completo seguido de boot a frio). RestartOrShutdown também aceita o boot híbrido do Fast Startup, detectado pelo evento 27 do Kernel-Boot. Suspensão, hibernação, logoff, bloqueio e troca de usuário nunca satisfazem a política."),
         [enum("BootValidationMode", 0, [("FullBootOnly", 0, ("Full boot only (new kernel session)", "Somente boot completo (nova sessão de kernel)")),
                                          ("RestartOrFullShutdown", 1, ("Restart or full shutdown (same as Full boot only)", "Reinicialização ou desligamento completo (igual a Somente boot completo)")),
                                          ("RestartOrShutdown", 2, ("Restart or any shutdown, including Fast Startup", "Reinicialização ou qualquer desligamento, inclusive Fast Startup"))],
               ("Mode:", "Modo:"))],
         impact=("Accepting Fast Startup lets users satisfy the policy with Shut down, but pending updates and driver resets may not be applied.",
                 "Aceitar o Fast Startup permite cumprir a política com Desligar, mas atualizações pendentes e reinício de drivers podem não ser aplicados."),
         deps=("Combined with Accept Hybrid Shutdown (OR): a Fast Startup boot counts when this mode is Restart or any shutdown OR Accept Hybrid Shutdown is enabled. A full shutdown (Fast Startup off) counts when Accept Full Shutdown is enabled (default).",
               "Combinada com Aceitar Desligamento Híbrido (OU): um boot com Fast Startup conta quando este modo é Reinicialização ou qualquer desligamento OU Aceitar Desligamento Híbrido está habilitada. Um desligamento completo (Fast Startup desligado) conta quando Aceitar Desligamento Completo está habilitada (padrão)."),
         consumer="PolicySettings.BootValidationMode -> BootTracker.HybridAccepted")

# ---------------------------------------------------------------- Uptime Management
elements("MaximumUptime", "Cat_Uptime",
         ("Configure Maximum Uptime", "Configurar o Uptime Máximo"),
         ("Absolute limit, in hours since the last valid boot. The final countdown ends at this limit, so it starts earlier by the duration of Configure Final Countdown. When the user has used all snoozes, the countdown follows the last one, also before this limit. When automatic restart is not allowed, the device keeps being notified instead. Snoozes never go beyond this limit; the last snooze is shortened when needed.",
          "Limite absoluto, em horas desde o último boot válido. A contagem regressiva final termina neste limite; portanto, começa antes dele, pelo tempo de Configurar a Contagem Regressiva Final. Quando o usuário já usou todos os adiamentos, a contagem vem depois do último, também antes deste limite. Quando a reinicialização automática não é permitida, o dispositivo continua apenas sendo notificado. Os adiamentos nunca ultrapassam este limite; o último adiamento é encurtado quando necessário."),
         [dec("MaximumUptimeHours", 168, 4, 8760, ("Maximum uptime (hours):", "Uptime máximo (horas):"))],
         impact=("168 hours = 7 days.", "168 horas = 7 dias."),
         deps=("Must be greater than Initial Warning Threshold.", "Precisa ser maior que o Limite do Aviso Inicial."),
         consumer="PolicySettings.MaximumUptimeHours -> DeadlineCalculator")

elements("InitialWarningThreshold", "Cat_Uptime",
         ("Configure Initial Warning Threshold", "Configurar o Limite do Aviso Inicial"),
         ("Uptime, in hours, after which the first notification is shown and snoozes become available.",
          "Uptime, em horas, a partir do qual a primeira notificação é exibida e os adiamentos ficam disponíveis."),
         [dec("WarningThresholdHours", 120, 1, 8760, ("Warning threshold (hours):", "Limite do aviso (horas):"))],
         deps=("Must be lower than Maximum Uptime.", "Precisa ser menor que o Uptime Máximo."),
         consumer="PolicySettings.WarningThresholdHours -> RebootEngine")

elements("UptimeCalculation", "Cat_Uptime",
         ("Configure Uptime Calculation", "Configurar o Cálculo do Uptime"),
         ("Selects whether time spent in sleep or hibernation counts as uptime. IncludeSleep uses the same clock as Task Manager (GetTickCount64). ExcludeSleep counts only time in which the device was running (QueryUnbiasedInterruptTime); deadlines shown to the user are then estimates, because they move when the device sleeps.",
          "Define se o tempo em suspensão ou hibernação conta como uptime. IncludeSleep usa o mesmo relógio do Gerenciador de Tarefas (GetTickCount64). ExcludeSleep conta apenas o tempo em que o dispositivo esteve em execução (QueryUnbiasedInterruptTime); os prazos exibidos passam a ser estimativas, pois se movem quando o dispositivo suspende."),
         [enum("UptimeCalculation", 0, [("IncludeSleep", 0, ("Include sleep and hibernation", "Incluir suspensão e hibernação")),
                                         ("ExcludeSleep", 1, ("Count only running time", "Contar só o tempo em execução"))],
               ("Calculation:", "Cálculo:"))],
         consumer="PolicySettings.UptimeCalculation -> RebootEngine, BootTracker")

boolean("AcceptFullShutdown", "Cat_Uptime", "AcceptFullShutdown", 1,
        ("Accept Full Shutdown", "Aceitar Desligamento Completo"),
        ("Defines whether a full shutdown followed by a cold boot satisfies the policy, in addition to a restart. The kind of the previous shutdown is read from the System event log (Kernel-Power event 109, or User32 event 1074 when that one is missing). When the kind cannot be determined, the boot is accepted, to avoid an undue restart, and the decision is logged.",
         "Define se um desligamento completo seguido de boot a frio satisfaz a política, além da reinicialização. O tipo do desligamento anterior é lido do log de eventos Sistema (evento 109 do Kernel-Power ou, na falta dele, evento 1074 do User32). Quando o tipo não pode ser determinado, o boot é aceito, para evitar uma reinicialização indevida, e a decisão é registrada."),
        ("A cold boot after a full shutdown starts a new cycle.", "Um boot a frio após desligamento completo inicia um novo ciclo."),
        ("Only a restart starts a new cycle; uptime keeps accumulating across a shutdown.", "Somente a reinicialização inicia um novo ciclo; o uptime continua acumulando após um desligamento."),
        consumer="PolicySettings.AcceptFullShutdown -> BootTracker.IsAccepted")

boolean("AcceptHybridShutdown", "Cat_Uptime", "AcceptHybridShutdown", 0,
        ("Accept Hybrid Shutdown", "Aceitar Desligamento Híbrido"),
        ("Defines whether a Fast Startup (hybrid) boot satisfies the policy. A hybrid boot resumes a hibernated kernel session, so the Windows uptime is not reset. The solution detects it through the Microsoft-Windows-Kernel-Boot event 27 (boot type 0x1). Fast Startup is never changed by the solution.",
         "Define se um boot híbrido (Fast Startup) satisfaz a política. O boot híbrido retoma uma sessão de kernel hibernada, então o uptime do Windows não é zerado. A solução o detecta pelo evento 27 do Microsoft-Windows-Kernel-Boot (tipo de boot 0x1). O Fast Startup nunca é alterado pela solução."),
        ("A hybrid boot starts a new cycle.", "Um boot híbrido inicia um novo ciclo."),
        ("A hybrid boot does not start a new cycle.", "Um boot híbrido não inicia um novo ciclo."),
        impact=("Leave disabled when the goal is to apply updates and reset the kernel.", "Mantenha desabilitada quando o objetivo é aplicar atualizações e reiniciar o kernel."),
        consumer="PolicySettings.AcceptHybridShutdown -> BootTracker.IsAccepted")

elements("FirstInstallationGracePeriod", "Cat_Uptime",
         ("Configure First Installation Grace Period", "Configurar a Carência da Primeira Instalação"),
         ("Minimum time, in hours, between the first run of the solution on a device and an automatic restart. It protects devices that already exceed the maximum uptime when the solution is installed. A restart of the device in the meantime does not end it.",
          "Tempo mínimo, em horas, entre a primeira execução da solução em um dispositivo e uma reinicialização automática. Protege dispositivos que já ultrapassam o uptime máximo quando a solução é instalada. Uma reinicialização do dispositivo nesse meio-tempo não encerra a carência."),
         [dec("FirstInstallGraceHours", 24, 0, 720, ("Grace period (hours):", "Carência (horas):"))],
         consumer="PolicySettings.FirstInstallGraceHours -> DeadlineCalculator")

# ---------------------------------------------------------------- Restart Enforcement
boolean("EnableMandatoryRestart", "Cat_Enforcement", "MandatoryRestart", 0,
        ("Enable Mandatory Restart", "Habilitar Reinicialização Obrigatória"),
        ("Explicit acknowledgment that devices may be restarted automatically when the deadline expires. It only has effect when Management Mode is Enforce and audit mode is disabled.",
         "Reconhecimento explícito de que os dispositivos podem ser reiniciados automaticamente quando o prazo vencer. Só tem efeito quando o Modo de Gerenciamento é Enforce e o modo de auditoria está desabilitado."),
        ("At the end of the final countdown the device is restarted using Configure Restart Behavior.",
         "Ao final da contagem regressiva o dispositivo é reiniciado conforme Configurar o Comportamento da Reinicialização."),
        ("The final countdown is replaced by repeated critical notifications; the device is never restarted automatically.",
         "A contagem regressiva final é substituída por notificações críticas repetidas; o dispositivo nunca é reiniciado automaticamente."),
        impact=("Users can lose unsaved work if Force Apps After Countdown is selected.", "Usuários podem perder trabalho não salvo se Forçar Aplicativos Após a Contagem estiver selecionado."),
        consumer="PolicySettings.MandatoryRestart -> RebootEngine.ResolveMode")

elements("RestartDeadline", "Cat_Enforcement",
         ("Configure Minimum Notice", "Configurar o Aviso Mínimo"),
         ("Minimum notice, in hours, between the first notification of a cycle and an automatic restart. When a device is first notified close to (or after) the maximum uptime, the deadline is moved so that the user always gets at least this notice. It also holds when all snoozes are used up, and it begins again when automatic restart is turned on for a device that was only notified before. The final countdown is its last part. The deadline itself is set by Configure Maximum Uptime. Version 1.0 called this policy Restart Deadline.",
          "Aviso mínimo, em horas, entre a primeira notificação de um ciclo e uma reinicialização automática. Quando o dispositivo é notificado pela primeira vez perto (ou depois) do uptime máximo, o prazo é movido para que o usuário sempre tenha pelo menos este aviso. Ele também vale quando todos os adiamentos foram usados, e recomeça quando a reinicialização automática é habilitada para um dispositivo que antes era apenas notificado. A contagem regressiva final é a última parte dele. O prazo em si é definido por Configurar o Uptime Máximo. A versão 1.0 chamava esta política de Prazo da Reinicialização."),
         [dec("MinimumNoticeHours", 4, 0, 168, ("Minimum notice (hours):", "Aviso mínimo (horas):"))],
         consumer="PolicySettings.MinimumNoticeHours -> DeadlineCalculator")

elements("FinalCountdown", "Cat_Enforcement",
         ("Configure Final Countdown", "Configurar a Contagem Regressiva Final"),
         ("Duration of the final countdown shown before the automatic restart. When nobody could see it, because the device was asleep or no user was signed in, it is shown again before the restart, normally for at least 5 minutes.",
          "Duração da contagem regressiva final exibida antes da reinicialização automática. Quando ninguém pôde vê-la, porque o dispositivo estava suspenso ou sem usuário conectado, ela é exibida de novo antes da reinicialização, normalmente por pelo menos 5 minutos."),
         [dec("FinalCountdownMinutes", 15, 5, 240, ("Countdown (minutes):", "Contagem (minutos):"))],
         consumer="PolicySettings.FinalCountdownMinutes -> RebootEngine")

elements("RestartBehavior", "Cat_Enforcement",
         ("Configure Restart Behavior", "Configurar o Comportamento da Reinicialização"),
         ("What happens to open applications, and how often the restart is tried, at the end of the countdown. Graceful asks Windows once and lets an application with unsaved work block the restart. Mandatory does the same and tries again, with a new countdown, up to Configure Restart Retry Limit. ForceAppsAfterCountdown closes applications even with unsaved work and must be chosen explicitly. When Windows itself refuses the request no application was closed, and it is tried again in every mode. A restart that the user starts or schedules never forces applications to close.",
          "O que acontece com os aplicativos abertos, e quantas vezes a reinicialização é tentada, ao final da contagem. Graceful pede ao Windows uma única vez e permite que um aplicativo com trabalho não salvo bloqueie a reinicialização. Mandatory faz o mesmo e tenta de novo, com nova contagem, até Configurar o Limite de Tentativas de Reinicialização. ForceAppsAfterCountdown fecha os aplicativos mesmo com trabalho não salvo e precisa ser escolhido explicitamente. Quando o próprio Windows recusa o pedido, nenhum aplicativo foi fechado e ele é repetido em qualquer modo. Uma reinicialização iniciada ou agendada pelo usuário nunca força o fechamento de aplicativos."),
         [enum("RestartBehavior", 1, [("Graceful", 0, ("Graceful (single attempt, apps may block)", "Graceful (uma tentativa, apps podem bloquear)")),
                                       ("Mandatory", 1, ("Mandatory (retry, apps may block)", "Mandatory (novas tentativas, apps podem bloquear)")),
                                       ("ForceAppsAfterCountdown", 2, ("Force apps after countdown (data loss risk)", "Forçar apps após a contagem (risco de perda de dados)"))],
               ("Behavior:", "Comportamento:"))],
         impact=("Force Apps After Countdown can discard unsaved documents.", "Forçar Aplicativos Após a Contagem pode descartar documentos não salvos."),
         consumer="PolicySettings.RestartBehavior -> RebootEngine, RestartExecutor")

boolean("ReopenAppsAfterRestart", "Cat_Enforcement", "ReopenAppsAfterRestart", 1,
        ("Reopen Applications After Restart", "Reabrir Aplicativos Após a Reinicialização"),
        ("Asks Windows to reopen the applications that support it, such as Microsoft Office apps and browsers, when the user signs in after a restart made by this solution (SHUTDOWN_RESTARTAPPS). Applications decide by themselves whether they register for this with RegisterApplicationRestart.",
         "Pede ao Windows para reabrir os aplicativos compatíveis, como os do Microsoft Office e navegadores, quando o usuário entrar após uma reinicialização feita por esta solução (SHUTDOWN_RESTARTAPPS). Cada aplicativo decide se faz esse registro com RegisterApplicationRestart."),
        ("Windows reopens the applications that registered for it.", "O Windows reabre os aplicativos que fizeram o registro."),
        ("Applications are not reopened by this solution.", "A solução não reabre aplicativos."),
        consumer="PolicySettings.ReopenAppsAfterRestart -> RebootEngine, RestartPlan", since="2.0")

elements("NoUserLoggedOnBehavior", "Cat_Enforcement",
         ("Configure Behavior When No User Is Logged On", "Configurar o Comportamento Sem Usuário Conectado"),
         ("What happens when the deadline expires and no interactive user session exists. RestartAtDeadline restarts at the deadline without a countdown, because there is nobody to warn; Configure Deadline Precedence decides whether maintenance windows and active hours are awaited. WaitForUser keeps the device as is until a user signs in and then applies the post-logon grace period and the countdown.",
          "O que acontece quando o prazo vence e não existe sessão interativa. RestartAtDeadline reinicia no prazo, sem contagem, pois não há quem avisar; Configurar a Precedência do Prazo define se as janelas de manutenção e o horário ativo são aguardados. WaitForUser mantém o dispositivo até um usuário entrar e então aplica a carência pós-logon e a contagem."),
         [enum("NoUserBehavior", 0, [("RestartAtDeadline", 0, ("Restart at the deadline", "Reiniciar no prazo")),
                                      ("WaitForUser", 1, ("Wait for a user session", "Aguardar uma sessão de usuário"))],
               ("Behavior:", "Comportamento:"))],
         consumer="PolicySettings.NoUserBehavior -> RebootEngine")

elements("OverdueDeviceBehavior", "Cat_Enforcement",
         ("Configure Overdue Device Behavior", "Configurar o Comportamento de Dispositivo Vencido"),
         ("Applies when the first reminder of a cycle comes so late that the final countdown should already have started, for example because the device was asleep or the solution was just installed. GraceThenCountdown gives the time of Configure Minimum Notice, with the remaining snoozes. FinalCountdownAfterGrace offers no snooze: the final countdown ends when the time of Configure Post-Logon Grace Period has passed since that reminder.",
          "Aplica-se quando o primeiro lembrete de um ciclo ocorre tão tarde que a contagem final já deveria ter começado, por exemplo porque o dispositivo estava suspenso ou a solução acabou de ser instalada. GraceThenCountdown concede o tempo de Configurar o Aviso Mínimo, com os adiamentos restantes. FinalCountdownAfterGrace não oferece adiamento: a contagem final termina quando passa o tempo de Configurar a Carência Pós-Logon desde esse lembrete."),
         [enum("OverdueBehavior", 0, [("GraceThenCountdown", 0, ("Minimum notice with remaining snoozes", "Aviso mínimo com adiamentos restantes")),
                                       ("FinalCountdownAfterGrace", 1, ("Final countdown after grace period", "Contagem final após a carência"))],
               ("Behavior:", "Comportamento:"))],
         consumer="PolicySettings.OverdueBehavior -> DeadlineCalculator")

elements("PostResumeGracePeriod", "Cat_Enforcement",
         ("Configure Post-Resume Grace Period", "Configurar a Carência Pós-Retorno"),
         ("Minimum time between a resume of the device from sleep or hibernation and an automatic restart. Together with Configure Post-Logon Grace Period it can put the restart off up to three times per cycle.",
          "Tempo mínimo entre o retorno do dispositivo de suspensão ou hibernação e uma reinicialização automática. Junto com Configurar a Carência Pós-Logon, pode adiar a reinicialização até três vezes por ciclo."),
         [dec("PostResumeGraceMinutes", 30, 5, 1440, ("Grace (minutes):", "Carência (minutos):"))],
         consumer="PolicySettings.PostResumeGraceMinutes -> DeadlineCalculator")

elements("PostLogonGracePeriod", "Cat_Enforcement",
         ("Configure Post-Logon Grace Period", "Configurar a Carência Pós-Logon"),
         ("Minimum time between a logon and an automatic restart, so that the device is not restarted right after a logon without warning. Together with Configure Post-Resume Grace Period it can put the restart off up to three times per cycle.",
          "Tempo mínimo entre o logon de um usuário e uma reinicialização automática, para que o dispositivo não reinicie logo após um logon sem aviso. Junto com Configurar a Carência Pós-Retorno, pode adiar a reinicialização até três vezes por ciclo."),
         [dec("PostLogonGraceMinutes", 30, 5, 1440, ("Grace (minutes):", "Carência (minutos):"))],
         consumer="PolicySettings.PostLogonGraceMinutes -> DeadlineCalculator")

elements("RestartRetryLimit", "Cat_Enforcement",
         ("Configure Restart Retry Limit", "Configurar o Limite de Tentativas de Reinicialização"),
         ("How many times an automatic restart is tried again in one cycle after an attempt that did not restart the device, for example because an application blocked it. With 3 there are up to four attempts. After the last one the device stays in RestartPending with critical notifications and the failure is reported. With the Graceful behavior only a request that Windows refused is tried again.",
          "Quantas vezes a reinicialização automática é tentada de novo em um ciclo depois de uma tentativa que não reiniciou o dispositivo, por exemplo porque um aplicativo a bloqueou. Com 3 são até quatro tentativas. Depois da última o dispositivo fica em RestartPending com notificações críticas e a falha é reportada. No comportamento Graceful só é repetido um pedido que o Windows recusou."),
         [dec("RestartRetryLimit", 3, 0, 10, ("Retries after the first attempt:", "Novas tentativas após a primeira:"))],
         consumer="PolicySettings.RestartRetryLimit -> RebootEngine")

elements("RestartFailureCooldown", "Cat_Enforcement",
         ("Configure Restart Failure Cooldown", "Configurar o Intervalo Após Falha de Reinicialização"),
         ("Time to wait, after an attempt that did not restart the device, before a new countdown starts.",
          "Tempo de espera, depois de uma tentativa que não reiniciou o dispositivo, até uma nova contagem."),
         [dec("RestartRetryCooldownMinutes", 30, 5, 1440, ("Cooldown (minutes):", "Intervalo (minutos):"))],
         consumer="PolicySettings.RestartRetryCooldownMinutes -> RebootEngine")

# ---------------------------------------------------------------- Progressive Snooze
boolean("EnableSnooze", "Cat_Snooze", "SnoozeEnabled", 1,
        ("Enable Snooze", "Habilitar Adiamento"),
        ("Allows the user to postpone the restart with the Remind me later button.",
         "Permite que o usuário adie a reinicialização pelo botão Lembrar mais tarde."),
        ("Snoozes follow Configure Snooze Strategy.", "Os adiamentos seguem Configurar a Estratégia de Adiamento."),
        ("No snooze is offered: the user can only restart now or schedule (when allowed).",
         "Nenhum adiamento é oferecido: o usuário só pode reiniciar agora ou agendar (quando permitido)."),
        consumer="PolicySettings.SnoozeEnabled -> SnoozeCalculator")

elements("SnoozeStrategy", "Cat_Snooze",
         ("Configure Snooze Strategy", "Configurar a Estratégia de Adiamento"),
         ("Progressive uses the snooze sequence in order (each snooze shorter). Fixed always uses the first value of the sequence up to Maximum Snoozes. DeadlineOnly uses the first value with no count limit until the absolute deadline. NoSnooze shows notifications and the final countdown only. AuditOnly forces audit mode.",
          "Progressive usa a sequência na ordem (cada adiamento menor). Fixed usa sempre o primeiro valor da sequência até o Máximo de Adiamentos. DeadlineOnly usa o primeiro valor sem limite de quantidade até o prazo absoluto. NoSnooze exibe só notificações e a contagem final. AuditOnly força o modo de auditoria."),
         [enum("SnoozeStrategy", 0, [("Progressive", 0, ("Progressive", "Progressivo")),
                                      ("Fixed", 1, ("Fixed", "Fixo")),
                                      ("DeadlineOnly", 2, ("Until the deadline", "Até o prazo")),
                                      ("NoSnooze", 3, ("No snooze", "Sem adiamento")),
                                      ("AuditOnly", 4, ("Audit only", "Somente auditoria"))],
               ("Strategy:", "Estratégia:"))],
         impact=("No strategy allows infinite snoozes: the absolute deadline always applies.", "Nenhuma estratégia permite adiamentos infinitos: o prazo absoluto sempre se aplica."),
         consumer="PolicySettings.SnoozeStrategy -> SnoozeCalculator")

elements("SnoozeSequence", "Cat_Snooze",
         ("Configure Snooze Sequence", "Configurar a Sequência de Adiamentos"),
         ("Comma-separated list of snooze durations in minutes. Progressive requires a strictly decreasing list. If Maximum Snoozes is larger than the list, the last value is reused.",
          "Lista de durações em minutos, separadas por vírgula. Progressive exige lista estritamente decrescente. Se o Máximo de Adiamentos for maior que a lista, o último valor é reutilizado."),
         [text("SnoozeSequence", "480,240,120,60,30", 200, ("Sequence (minutes):", "Sequência (minutos):"),
               ("Example: 480,240,120,60,30", "Exemplo: 480,240,120,60,30"))],
         deps=("Enable Snooze must be enabled.", "Habilitar Adiamento precisa estar habilitada."),
         consumer="PolicySettings.SnoozeSequenceMinutes -> SnoozeCalculator")

elements("MaximumSnoozes", "Cat_Snooze",
         ("Configure Maximum Snoozes", "Configurar o Máximo de Adiamentos"),
         ("Number of snoozes a cycle allows (ignored by DeadlineOnly). When the last one ends, the final countdown starts, also before the maximum uptime. Snoozes are counted per device, not per user, and survive service restarts and upgrades. Uninstalling removes the cycle state, so installing again after an uninstall starts a new count.",
          "Quantidade de adiamentos por ciclo (ignorado por DeadlineOnly). Quando o último termina, a contagem final começa, também antes do uptime máximo. Os adiamentos são contados por dispositivo, não por usuário, e sobrevivem a reinício do serviço e atualização. A desinstalação remove o estado do ciclo; instalar de novo após desinstalar começa uma nova contagem."),
         [dec("MaximumSnoozes", 5, 0, 20, ("Snoozes:", "Adiamentos:"))],
         consumer="PolicySettings.MaximumSnoozes -> SnoozeCalculator")

elements("MinimumSnoozeDuration", "Cat_Snooze",
         ("Configure Minimum Snooze Duration", "Configurar a Duração Mínima do Adiamento"),
         ("When a snooze must be shortened to respect the deadline and would become shorter than this value, no snooze is offered; the reminders go on until the final countdown starts.",
          "Quando um adiamento precisa ser encurtado para respeitar o prazo e ficaria menor que este valor, nenhum adiamento é oferecido; os lembretes continuam até a contagem final começar."),
         [dec("MinimumSnoozeMinutes", 15, 5, 240, ("Minimum (minutes):", "Mínimo (minutos):"))],
         consumer="PolicySettings.MinimumSnoozeMinutes -> SnoozeCalculator")

boolean("AllowUserSelectedSnooze", "Cat_Snooze", "AllowUserSelectedSnooze", 0,
        ("Allow User Selected Snooze", "Permitir Adiamento Escolhido pelo Usuário"),
        ("Lets the user pick a shorter snooze than the one offered (15 min, 30 min, 1 h, 2 h, 4 h, 8 h, 24 h, up to the current maximum). Each choice consumes one snooze.",
         "Permite ao usuário escolher um adiamento menor que o oferecido (15 min, 30 min, 1 h, 2 h, 4 h, 8 h, 24 h, até o máximo atual). Cada escolha consome um adiamento."),
        ("The snooze button offers a list of durations.", "O botão de adiamento oferece uma lista de durações."),
        ("The snooze always uses the duration defined by the strategy.", "O adiamento sempre usa a duração definida pela estratégia."),
        consumer="PolicySettings.AllowUserSelectedSnooze -> SnoozeCalculator.Options")

elements("IgnoredNotificationBehavior", "Cat_Snooze",
         ("Configure Ignored Notification Behavior", "Configurar o Comportamento de Notificação Ignorada"),
         ("A notification is ignored when the dialog stays open without interaction for the timeout. RemindAgain shows it again after the repeat interval without consuming a snooze. ConsumeSnooze counts it as one snooze. Closing the window never grants an extra snooze.",
          "Uma notificação é ignorada quando a janela fica aberta sem interação durante o tempo limite. RemindAgain exibe de novo após o intervalo de repetição sem consumir adiamento. ConsumeSnooze conta como um adiamento. Fechar a janela nunca concede adiamento adicional."),
         [enum("IgnoredNotificationBehavior", 0, [("RemindAgain", 0, ("Remind again (no snooze consumed)", "Lembrar novamente (sem consumir adiamento)")),
                                                   ("ConsumeSnooze", 1, ("Consume one snooze", "Consumir um adiamento"))],
               ("Behavior:", "Comportamento:")),
          dec("IgnoredNotificationTimeoutMinutes", 10, 1, 240, ("Timeout (minutes):", "Tempo limite (minutos):"))],
         consumer="PolicySettings.IgnoredNotificationBehavior -> RebootEngine.OnNotificationIgnored")

elements("NotificationRepeatInterval", "Cat_Snooze",
         ("Configure Notification Repeat Interval", "Configurar o Intervalo de Repetição da Notificação"),
         ("Interval between reminders while no snooze is running (for example after the window was closed or ignored).",
          "Intervalo entre lembretes quando nenhum adiamento está em curso (por exemplo após fechar ou ignorar a janela)."),
         [dec("NotificationRepeatMinutes", 30, 5, 1440, ("Interval (minutes):", "Intervalo (minutos):"))],
         consumer="PolicySettings.NotificationRepeatMinutes -> RebootEngine")

# ---------------------------------------------------------------- Notifications
elements("NotificationMode", "Cat_Notifications",
         ("Configure Notification Mode", "Configurar o Modo de Notificação"),
         ("Selects the channels used for reminders. The final countdown always uses the dialog, because a toast can be silenced by Do Not Disturb, Focus or user settings.",
          "Seleciona os canais usados nos lembretes. A contagem final sempre usa a janela, pois um toast pode ser silenciado por Não Incomodar, Foco ou configurações do usuário."),
         [enum("NotificationMode", 3, [("ToastOnly", 0, ("Toast only", "Somente toast")),
                                        ("DialogOnly", 1, ("Dialog only", "Somente janela")),
                                        ("ToastAndDialog", 2, ("Toast and dialog", "Toast e janela")),
                                        ("ToastWithDialogFallback", 3, ("Toast with dialog fallback", "Toast com janela de contingência"))],
               ("Mode:", "Modo:"))],
         deps=("Enable Toast Notifications and Enable WPF Notifications can turn a channel off.", "Habilitar Notificações Toast e Habilitar Notificações WPF podem desligar um canal."),
         consumer="PolicySettings.NotificationMode -> AgentController")

boolean("EnableToastNotifications", "Cat_Notifications", "ToastEnabled", 1,
        ("Enable Toast Notifications", "Habilitar Notificações Toast"),
        ("Allows Windows toast notifications. Toasts are shown by the user agent with its own AppUserModelID.",
         "Permite notificações toast do Windows. Os toasts são exibidos pelo agente do usuário com AppUserModelID próprio."),
        ("Toasts are used as the notification mode defines.", "Os toasts são usados conforme o modo de notificação."),
        ("Toasts are never used; with Configure Toast Fallback set to OnFailureOrDisabled (default) the reminders use the dialog.", "Toasts nunca são usados; com Configurar a Contingência do Toast em OnFailureOrDisabled (padrão) os lembretes usam a janela."),
        consumer="PolicySettings.ToastEnabled -> AgentController")

boolean("EnableWpfNotifications", "Cat_Notifications", "DialogEnabled", 1,
        ("Enable WPF Notifications", "Habilitar Notificações WPF"),
        ("Allows the corporate dialog for reminders. The final countdown always uses the dialog when an automatic restart is configured.",
         "Permite a janela corporativa nos lembretes. A contagem final sempre usa a janela quando há reinicialização automática."),
        ("The dialog is used as the notification mode defines.", "A janela é usada conforme o modo de notificação."),
        ("Reminders use toasts only (the final countdown still opens the dialog).", "Os lembretes usam somente toast (a contagem final ainda abre a janela)."),
        consumer="PolicySettings.DialogEnabled -> AgentController")

elements("ToastFallback", "Cat_Notifications",
         ("Configure Toast Fallback", "Configurar a Contingência do Toast"),
         ("When the dialog replaces a toast. OnFailure: the toast could not be shown. OnFailureOrDisabled: also when the user or a policy turned off the notifications of this application, or Enable Toast Notifications is disabled. Windows does not tell applications about Focus and Do Not Disturb, so a toast silenced by them counts as shown.",
          "Quando a janela substitui um toast. OnFailure: o toast não pôde ser exibido. OnFailureOrDisabled: também quando o usuário ou uma política desativou as notificações deste aplicativo, ou quando Habilitar Notificações Toast está desabilitada. O Windows não informa aos aplicativos o Foco e o Não Incomodar; portanto, um toast silenciado por eles conta como exibido."),
         [enum("ToastFallback", 2, [("None", 0, ("No fallback", "Sem contingência")),
                                     ("OnFailure", 1, ("When the toast fails", "Quando o toast falhar")),
                                     ("OnFailureOrDisabled", 2, ("When it fails or notifications are disabled", "Quando falhar ou as notificações estiverem desativadas"))],
               ("Fallback:", "Contingência:"))],
         consumer="PolicySettings.ToastFallback -> AgentController")

elements("NotificationPosition", "Cat_Notifications",
         ("Configure Notification Position", "Configurar a Posição da Notificação"),
         ("Position of the reminder dialog in the work area of the monitor under the mouse pointer. Applies to every stage, including the final countdown.",
          "Posição da janela de lembrete na área de trabalho do monitor sob o ponteiro do mouse. Vale para todos os estágios, inclusive a contagem final."),
         [enum("DialogPosition", 0, [("Center", 0, ("Center", "Centro")),
                                      ("BottomRight", 1, ("Bottom right", "Inferior direito")),
                                      ("TopRight", 2, ("Top right", "Superior direito"))],
               ("Position:", "Posição:"))],
         consumer="PolicySettings.DialogPosition -> ReminderWindow")

elements("NotificationSound", "Cat_Notifications",
         ("Configure Notification Sound", "Configurar o Som da Notificação"),
         ("Sound of the toasts and of the dialog. Alarm uses the reminder sound, and the looping alarm sound for the toast of the final countdown (shown in the ToastAndDialog mode). Silent plays nothing, also during the final countdown.",
          "Som dos toasts e da janela. Alarm usa o som de lembrete e, no toast da contagem final (exibido no modo ToastAndDialog), o som de alarme em repetição. Silent não toca nada, inclusive na contagem final."),
         [enum("NotificationSound", 0, [("Default", 0, ("Default", "Padrão")),
                                         ("Silent", 1, ("Silent", "Silencioso")),
                                         ("Alarm", 2, ("Alarm", "Alarme"))],
               ("Sound:", "Som:"))],
         consumer="PolicySettings.NotificationSound -> ToastService, AgentController")

elements("NotificationPriority", "Cat_Notifications",
         ("Configure Notification Priority", "Configurar a Prioridade da Notificação"),
         ("How insistent a toast is. Normal uses a standard toast. High keeps the toast on screen until the user acts. Urgent also asks Windows to show it during Do Not Disturb, which the user can allow or not; it needs Windows 11 version 22H2 or later and is the same as High on older versions. The critical stage always uses high priority and the toast of the final countdown always stays on screen.",
          "O quanto um toast insiste. Normal usa um toast padrão. High mantém o toast na tela até a ação do usuário. Urgent também pede ao Windows para exibi-lo durante o Não Incomodar, o que o usuário pode permitir ou não; exige o Windows 11 versão 22H2 ou posterior e é igual a High nas versões anteriores. O estágio crítico sempre usa prioridade alta e o toast da contagem final sempre permanece na tela."),
         [enum("NotificationPriority", 1, [("Normal", 0, ("Normal", "Normal")),
                                            ("High", 1, ("High", "Alta")),
                                            ("Urgent", 2, ("Urgent", "Urgente"))],
               ("Priority:", "Prioridade:"))],
         consumer="PolicySettings.NotificationPriority -> ToastService, AgentController")

elements("WindowBehavior", "Cat_Notifications",
         ("Configure Window Behavior", "Configurar o Comportamento da Janela"),
         ("What closing the reminder dialog does. CloseAndRemind closes it and reminds again after the repeat interval. MinimizeToTray hides it to the notification area icon. Closing is logged and never consumes or grants a snooze.",
          "O que fechar a janela de lembrete faz. CloseAndRemind fecha e lembra de novo após o intervalo de repetição. MinimizeToTray oculta no ícone da área de notificação. O fechamento é registrado e nunca consome nem concede adiamento."),
         [enum("WindowCloseBehavior", 0, [("CloseAndRemind", 0, ("Close and remind later", "Fechar e lembrar depois")),
                                           ("MinimizeToTray", 1, ("Minimize to notification area", "Minimizar para a área de notificação"))],
               ("Behavior:", "Comportamento:"))],
         consumer="PolicySettings.WindowCloseBehavior -> ReminderWindow")

elements("FinalCountdownVisibility", "Cat_Notifications",
         ("Configure Final Countdown Visibility", "Configurar a Visibilidade da Contagem Final"),
         ("AlwaysVisible keeps the countdown on top; it cannot be minimized and closing it is ignored. AllowMinimize turns closing into minimizing and the window stays minimized. AllowCloseAndReopen lets the user close it; with Restore Notification Agent Automatically enabled the window is shown again within about a minute. Global input is never blocked.",
          "AlwaysVisible mantém a contagem em primeiro plano; não pode ser minimizada e fechar é ignorado. AllowMinimize transforma fechar em minimizar e a janela fica minimizada. AllowCloseAndReopen permite fechar; com Restaurar o Agente de Notificação Automaticamente habilitado, a janela volta em cerca de um minuto. A entrada global nunca é bloqueada."),
         [enum("FinalCountdownVisibility", 1, [("AlwaysVisible", 0, ("Always visible", "Sempre visível")),
                                                ("AllowMinimize", 1, ("Allow minimize", "Permitir minimizar")),
                                                ("AllowCloseAndReopen", 2, ("Allow close and reopen", "Permitir fechar e reabrir"))],
               ("Visibility:", "Visibilidade:"))],
         consumer="PolicySettings.FinalCountdownVisibility -> ReminderWindow")

# ---------------------------------------------------------------- Corporate Branding
_txt_note = ("Plain text. It is never interpreted as code, HTML or XAML.", "Texto simples. Nunca é interpretado como código, HTML ou XAML.")

elements("CompanyName", "Cat_Branding", ("Configure Company Name", "Configurar o Nome da Empresa"),
         ("Company name shown in the dialog header and available as {CompanyName}. " + _txt_note[0],
          "Nome da empresa exibido no cabeçalho da janela e disponível como {CompanyName}. " + _txt_note[1]),
         [text("CompanyName", "", 100, ("Company name:", "Nome da empresa:"))],
         consumer="PolicySettings.CompanyName -> ReminderWindow, MessageTemplate")

elements("DepartmentName", "Cat_Branding", ("Configure Department Name", "Configurar o Nome do Departamento"),
         ("Department shown next to the company name in the dialog header and available as {DepartmentName}. " + _txt_note[0],
          "Departamento exibido ao lado do nome da empresa no cabeçalho da janela e disponível como {DepartmentName}. " + _txt_note[1]),
         [text("DepartmentName", "", 100, ("Department:", "Departamento:"))],
         consumer="PolicySettings.DepartmentName -> ReminderWindow, MessageTemplate")

elements("ApplicationDisplayName", "Cat_Branding", ("Configure Application Display Name", "Configurar o Nome de Exibição da Aplicação"),
         ("Name of the application shown in the dialog, the notification area and as the toast sender. White-label: no vendor name is shown when it is set.",
          "Nome da aplicação exibido na janela, na área de notificação e como remetente do toast. White-label: nenhum nome de fornecedor é exibido quando configurado."),
         [text("ApplicationDisplayName", "Reboot Manager", 64, ("Display name:", "Nome de exibição:"))],
         consumer="PolicySettings.ApplicationDisplayName -> ReminderWindow, ToastShortcut, ToastService")

_img = ("Accepted: absolute local path (for example C:\\ProgramData\\Jornada365\\RebootManager\\Assets\\logo.png), UNC path or https:// URL (remote sources require Configure Remote Branding Resources). Formats: PNG, JPG, ICO; maximum 2 MB and 4096 px. Invalid or missing images fall back to the built-in image.",
        "Aceita: caminho local absoluto (por exemplo C:\\ProgramData\\Jornada365\\RebootManager\\Assets\\logo.png), caminho UNC ou URL https:// (fontes remotas exigem Configurar Recursos Remotos de Identidade). Formatos: PNG, JPG, ICO; máximo de 2 MB e 4096 px. Imagens ausentes ou inválidas são substituídas pela imagem padrão.")

elements("CompanyLogo", "Cat_Branding", ("Configure Company Logo", "Configurar o Logo da Empresa"),
         ("Logo shown in the dialog header and as the toast app logo. " + _img[0], "Logo exibido no cabeçalho da janela e como logo do toast. " + _img[1]),
         [text("LogoPath", "", 1024, ("Logo path or URL:", "Caminho ou URL do logo:"))],
         consumer="PolicySettings.LogoPath -> BrandingResolver")

elements("CorporateBanner", "Cat_Branding", ("Configure Corporate Banner", "Configurar o Banner Corporativo"),
         ("Banner shown at the top of the dialog (recommended 1040x240); toasts show only the logo. " + _img[0],
          "Banner exibido no topo da janela (recomendado 1040x240); os toasts mostram só o logotipo. " + _img[1]),
         [text("BannerPath", "", 1024, ("Banner path or URL:", "Caminho ou URL do banner:"))],
         consumer="PolicySettings.BannerPath -> BrandingResolver")

elements("NotificationIcon", "Cat_Branding", ("Configure Notification Icon", "Configurar o Ícone da Notificação"),
         ("Icon of the dialog header, the notification area (ICO files only; otherwise the built-in icon is used) and the toast sender registration. " + _img[0],
          "Ícone do cabeçalho da janela, da área de notificação (somente arquivos ICO; caso contrário, o ícone padrão) e do registro do remetente do toast. " + _img[1]),
         [text("NotificationIconPath", "", 1024, ("Icon path or URL:", "Caminho ou URL do ícone:"))],
         consumer="PolicySettings.NotificationIconPath -> BrandingResolver")

elements("PrimaryColor", "Cat_Branding", ("Configure Primary Color", "Configurar a Cor Primária"),
         ("Accent color of the header and the primary button, in #RRGGBB. Text color is chosen automatically for contrast; in high contrast mode system colors are used.",
          "Cor de destaque do cabeçalho e do botão principal, em #RRGGBB. A cor do texto é escolhida automaticamente pelo contraste; em alto contraste são usadas as cores do sistema."),
         [text("PrimaryColor", "#0F6CBD", 7, ("Color (#RRGGBB):", "Cor (#RRGGBB):"))],
         consumer="PolicySettings.PrimaryColor -> Theme")

elements("SecondaryColor", "Cat_Branding", ("Configure Secondary Color", "Configurar a Cor Secundária"),
         ("Second color of the header gradient, in #RRGGBB.", "Segunda cor do gradiente do cabeçalho, em #RRGGBB."),
         [text("SecondaryColor", "#0A3D73", 7, ("Color (#RRGGBB):", "Cor (#RRGGBB):"))],
         consumer="PolicySettings.SecondaryColor -> Theme")

elements("StatusColors", "Cat_Branding", ("Configure Status Colors", "Configurar as Cores de Status"),
         ("Colors of the Warning and Critical stage indicators, in #RRGGBB. Stages are also identified by icon and text, never by color only.",
          "Cores dos indicadores dos estágios Warning e Critical, em #RRGGBB. Os estágios também são identificados por ícone e texto, nunca só por cor."),
         [text("WarningColor", "#F7B500", 7, ("Warning color:", "Cor de atenção:")),
          text("CriticalColor", "#C42B1C", 7, ("Critical color:", "Cor crítica:"))],
         consumer="PolicySettings.WarningColor, CriticalColor -> Theme")

elements("Theme", "Cat_Branding", ("Configure Theme", "Configurar o Tema"),
         ("Light or dark appearance of the dialog. System follows the Windows app mode of the user. High contrast always wins.",
          "Aparência clara ou escura da janela. System segue o modo de aplicativos do Windows do usuário. O alto contraste sempre prevalece."),
         [enum("ThemeMode", 0, [("System", 0, ("System", "Sistema")), ("Light", 1, ("Light", "Claro")), ("Dark", 2, ("Dark", "Escuro"))],
               ("Theme:", "Tema:"))],
         consumer="PolicySettings.ThemeMode -> Theme")

elements("SupportUrl", "Cat_Branding", ("Configure Corporate Support URL", "Configurar a URL de Suporte Corporativo"),
         ("https:// address opened by the support link. Other schemes are rejected.",
          "Endereço https:// aberto pelo link de suporte. Outros esquemas são rejeitados."),
         [text("SupportUrl", "", 512, ("Support URL:", "URL de suporte:"))],
         consumer="PolicySettings.SupportUrl -> ReminderWindow")

elements("SupportEmail", "Cat_Branding", ("Configure Support Email", "Configurar o E-mail de Suporte"),
         ("Support e-mail shown in the dialog and available as {SupportEmail}. The support link writes to this address when Configure Corporate Support URL is empty.",
          "E-mail de suporte exibido na janela e disponível como {SupportEmail}. O link de suporte escreve para este endereço quando Configurar a URL de Suporte Corporativo está vazia."),
         [text("SupportEmail", "", 254, ("E-mail:", "E-mail:"))],
         consumer="PolicySettings.SupportEmail -> ReminderWindow, MessageTemplate")

elements("SupportPhone", "Cat_Branding", ("Configure Support Phone", "Configurar o Telefone de Suporte"),
         ("Support phone shown in the dialog and available as {SupportPhone}. Only digits, spaces and the characters \"+()-.\" are accepted.",
          "Telefone de suporte exibido na janela e disponível como {SupportPhone}. Somente dígitos, espaços e os caracteres \"+()-.\" são aceitos."),
         [text("SupportPhone", "", 40, ("Phone:", "Telefone:"))],
         consumer="PolicySettings.SupportPhone -> ReminderWindow, MessageTemplate")

elements("RemoteBrandingResources", "Cat_Branding", ("Configure Remote Branding Resources", "Configurar Recursos Remotos de Identidade"),
         ("Allows the service (LocalSystem) to copy branding images from UNC paths or https:// URLs into its protected cache. Only the listed hosts are accepted; redirects to other hosts, http:// and credentials in URLs are rejected. UNC access uses the computer account. Disabled by default.",
          "Permite que o serviço (LocalSystem) copie imagens de identidade de caminhos UNC ou URLs https:// para o cache protegido. Somente os hosts listados são aceitos; redirecionamentos para outros hosts, http:// e credenciais na URL são rejeitados. O acesso UNC usa a conta do computador. Desabilitado por padrão."),
         [check("AllowRemoteBranding", 0, ("Allow remote sources", "Permitir fontes remotas")),
          text("AllowedBrandingHosts", "", 512, ("Allowed hosts (comma-separated):", "Hosts permitidos (separados por vírgula):"),
               ("Example: cdn.contoso.com,fileserver01", "Exemplo: cdn.contoso.com,fileserver01"))],
         impact=("Downloaded files are validated (signature bytes, size, dimensions, optional SHA-256) and never executed.",
                 "Os arquivos baixados são validados (bytes de assinatura, tamanho, dimensões, SHA-256 opcional) e nunca executados."),
         consumer="PolicySettings.AllowRemoteBranding, AllowedBrandingHosts -> BrandingResolver")

elements("BrandingResourceHash", "Cat_Branding", ("Configure Branding Resource Hash", "Configurar o Hash dos Recursos de Identidade"),
         ("Optional SHA-256 (64 hexadecimal characters) for each image. When set, an image whose hash differs is rejected and the built-in image is used.",
          "SHA-256 opcional (64 caracteres hexadecimais) de cada imagem. Quando configurado, uma imagem com hash diferente é rejeitada e a imagem padrão é usada."),
         [text("LogoSha256", "", 64, ("Logo SHA-256:", "SHA-256 do logo:")),
          text("BannerSha256", "", 64, ("Banner SHA-256:", "SHA-256 do banner:")),
          text("IconSha256", "", 64, ("Icon SHA-256:", "SHA-256 do ícone:"))],
         consumer="PolicySettings.LogoSha256, BannerSha256, IconSha256 -> BrandingResolver")

# ---------------------------------------------------------------- Custom Messages
_vars = ("Variables: {CompanyName} {DepartmentName} {UserName} {ComputerName} {UptimeDays} {UptimeHours} {UptimeMinutes} {LastBootDate} {Deadline} {RemainingTime} {RemainingSnoozes} {NextSnooze} {Countdown} {SupportEmail} {SupportPhone}. Use \\n for a line break. Plain text only, up to 1024 characters.",
         "Variáveis: {CompanyName} {DepartmentName} {UserName} {ComputerName} {UptimeDays} {UptimeHours} {UptimeMinutes} {LastBootDate} {Deadline} {RemainingTime} {RemainingSnoozes} {NextSnooze} {Countdown} {SupportEmail} {SupportPhone}. Use \\n para quebrar linha. Somente texto simples, até 1024 caracteres.")

elements("NotificationTitle", "Cat_Messages", ("Configure Notification Title", "Configurar o Título da Notificação"),
         ("Title of the toast and of the dialog content, and the caption of the dialog window. " + _vars[0],
          "Título do toast e do conteúdo da janela, e a legenda da janela. " + _vars[1]),
         [text("NotificationTitle", "", 200, ("Notification title:", "Título da notificação:")),
          text("WindowTitle", "", 200, ("Window caption:", "Legenda da janela:"))],
         consumer="PolicySettings.NotificationTitle, WindowTitle -> ReminderText, MessageTemplate")

for _n, _v, _en, _pt, _sen, _spt in [
    ("InitialMessage", "InitialMessage", "Configure Initial Message", "Configurar a Mensagem Inicial", "Message of the Normal stage (first reminders).", "Mensagem do estágio Normal (primeiros lembretes)."),
    ("WarningMessage", "WarningMessage", "Configure Warning Message", "Configurar a Mensagem de Atenção", "Message of the Warning stage.", "Mensagem do estágio Warning."),
    ("CriticalMessage", "CriticalMessage", "Configure Critical Message", "Configurar a Mensagem Crítica", "Message of the Critical stage (no snooze left or deadline close).", "Mensagem do estágio Critical (sem adiamentos ou prazo próximo)."),
    ("FinalCountdownMessage", "FinalCountdownMessage", "Configure Final Countdown Message", "Configurar a Mensagem da Contagem Final", "Message shown during the final countdown.", "Mensagem exibida durante a contagem final."),
    ("Footer", "FooterMessage", "Configure Footer", "Configurar o Rodapé", "Footer text of the dialog.", "Texto do rodapé da janela."),
]:
    elements(_n, "Cat_Messages", (_en, _pt), (_sen + " " + _vars[0], _spt + " " + _vars[1]),
             [text(_v, "", 1024, ("Text:", "Texto:"))], consumer="PolicySettings.%s -> ReminderText, MessageTemplate" % _v)

for _n, _v, _en, _pt, _sen, _spt in [
    ("RestartButtonText", "RestartNowButtonText", "Configure Restart Button Text", "Configurar o Texto do Botão Reiniciar", "Text of the Restart now button.", "Texto do botão Reiniciar agora."),
    ("SnoozeButtonText", "SnoozeButtonText", "Configure Snooze Button Text", "Configurar o Texto do Botão Adiar", "Text of the Remind me later button. {NextSnooze} is available.", "Texto do botão Lembrar mais tarde. {NextSnooze} está disponível."),
    ("SchedulingButtonText", "ScheduleButtonText", "Configure Scheduling Button Text", "Configurar o Texto do Botão Agendar", "Text of the Schedule restart button.", "Texto do botão Agendar reinicialização."),
    ("SupportButtonText", "SupportButtonText", "Configure Support Button Text", "Configurar o Texto do Botão de Suporte", "Text of the support link.", "Texto do link de suporte."),
]:
    elements(_n, "Cat_Messages", (_en, _pt), (_sen + " Up to 40 characters; empty uses the built-in text.", _spt + " Até 40 caracteres; vazio usa o texto interno."),
             [text(_v, "", 40, ("Text:", "Texto:"))], consumer="PolicySettings.%s -> ReminderWindow" % _v)

# ---------------------------------------------------------------- Scheduling
boolean("EnableMaintenanceWindows", "Cat_Scheduling", "MaintenanceWindowEnabled", 0,
        ("Enable Maintenance Windows", "Habilitar Janelas de Manutenção"),
        ("Restricts automatic restarts (end of the countdown, or restart without a user) to the allowed days and hours. Snooze reminders are not affected.",
         "Restringe as reinicializações automáticas (fim da contagem, ou sem usuário) aos dias e horários permitidos. Os lembretes de adiamento não são afetados."),
        ("An automatic restart waits for the next window. At the absolute deadline it waits only when Configure Deadline Precedence is set to windows and exceptions first; by default the deadline wins.",
         "Uma reinicialização automática aguarda a próxima janela. No prazo absoluto só aguarda quando Configurar a Precedência do Prazo está em janelas e exceções primeiro; por padrão o prazo prevalece."),
        ("Automatic restarts may happen at any time when the deadline expires.", "As reinicializações automáticas podem ocorrer a qualquer hora quando o prazo vencer."),
        deps=("Configure Allowed Days, Configure Allowed Start Time, Configure Allowed End Time and Configure Deadline Precedence.",
              "Configurar os Dias Permitidos, Configurar o Horário Inicial Permitido, Configurar o Horário Final Permitido e Configurar a Precedência do Prazo."),
        consumer="PolicySettings.MaintenanceWindowEnabled -> MaintenanceCalendar")

_window = ("Enable Maintenance Windows must be enabled.", "Habilitar Janelas de Manutenção precisa estar habilitada.")

elements("AllowedDays", "Cat_Scheduling", ("Configure Allowed Days", "Configurar os Dias Permitidos"),
         ("Days of the maintenance window, comma-separated, using Mon,Tue,Wed,Thu,Fri,Sat,Sun. A window that crosses midnight belongs to the day on which it starts.",
          "Dias da janela de manutenção, separados por vírgula, usando Mon,Tue,Wed,Thu,Fri,Sat,Sun. Uma janela que atravessa a meia-noite pertence ao dia em que começa."),
         [text("AllowedDays", "Mon,Tue,Wed,Thu,Fri,Sat,Sun", 40, ("Days:", "Dias:"))],
         deps=_window, consumer="PolicySettings.AllowedDays -> MaintenanceCalendar")

elements("AllowedStartTime", "Cat_Scheduling", ("Configure Allowed Start Time", "Configurar o Horário Inicial Permitido"),
         ("Local start time of the maintenance window (HH:mm, 24 h). A window may cross midnight.",
          "Horário local de início da janela de manutenção (HH:mm, 24 h). A janela pode atravessar a meia-noite."),
         [text("MaintenanceStartTime", "22:00", 5, ("Start (HH:mm):", "Início (HH:mm):"))],
         deps=_window, consumer="PolicySettings.MaintenanceStartTime -> MaintenanceCalendar")

elements("AllowedEndTime", "Cat_Scheduling", ("Configure Allowed End Time", "Configurar o Horário Final Permitido"),
         ("Local end time of the maintenance window (HH:mm, 24 h).", "Horário local de fim da janela de manutenção (HH:mm, 24 h)."),
         [text("MaintenanceEndTime", "05:00", 5, ("End (HH:mm):", "Fim (HH:mm):"))],
         deps=_window, consumer="PolicySettings.MaintenanceEndTime -> MaintenanceCalendar")

elements("ActiveHours", "Cat_Scheduling", ("Configure Active Hours", "Configurar o Horário Ativo"),
         ("Hours in which the user normally works. Automatic restarts do not start inside active hours; at the absolute deadline Configure Deadline Precedence decides, and by default the deadline wins. These are the solution's own active hours; Windows Update active hours are not changed.",
          "Horas em que o usuário normalmente trabalha. Reinicializações automáticas não começam dentro do horário ativo; no prazo absoluto quem decide é Configurar a Precedência do Prazo e, por padrão, o prazo prevalece. É o horário ativo da própria solução; o horário ativo do Windows Update não é alterado."),
         [dec("ActiveHoursStart", 8, 0, 23, ("Start hour (0-23):", "Hora inicial (0-23):")),
          dec("ActiveHoursEnd", 17, 0, 23, ("End hour (0-23):", "Hora final (0-23):"))],
         enabled=("Automatic restarts wait until the end hour.", "As reinicializações automáticas aguardam a hora final."),
         unset=("no active hours apply.", "nenhum horário ativo é aplicado."),
         consumer="PolicySettings.ActiveHoursStart, ActiveHoursEnd -> MaintenanceCalendar")

boolean("AllowUserScheduledRestart", "Cat_Scheduling", "AllowUserScheduledRestart", 1,
        ("Allow User Scheduled Restart", "Permitir Reinicialização Agendada pelo Usuário"),
        ("Shows the Schedule restart button. The user picks a time from 15 minutes ahead up to the deadline. The device restarts at that time, after the final countdown, and until then the user can cancel the schedule. No reminders come before that countdown. Scheduling does not consume a snooze and never moves the deadline; if the deadline moves before the chosen time, the schedule is cancelled.",
         "Exibe o botão Agendar reinicialização. O usuário escolhe um horário a partir de 15 minutos à frente e até o prazo. O dispositivo reinicia nesse horário, depois da contagem final, e até lá o usuário pode cancelar o agendamento. Antes dessa contagem não há lembretes. Agendar não consome adiamento e nunca move o prazo; se o prazo passar a vir antes do horário escolhido, o agendamento é cancelado."),
        ("The Schedule restart button is shown.", "O botão Agendar reinicialização é exibido."),
        ("The button is hidden.", "O botão é ocultado."),
        consumer="PolicySettings.AllowUserScheduledRestart -> RebootEngine.ScheduleRestart")

elements("DeadlinePrecedence", "Cat_Scheduling", ("Configure Deadline Precedence", "Configurar a Precedência do Prazo"),
         ("DeadlineWins: at the absolute deadline the countdown starts even outside the maintenance window, inside active hours or during an exception. WindowsAndExceptionsFirst: the countdown waits for an allowed time and for exceptions to end (exceptions remain limited by Maximum Exception Duration).",
          "DeadlineWins: no prazo absoluto a contagem começa mesmo fora da janela de manutenção, dentro do horário ativo ou durante uma exceção. WindowsAndExceptionsFirst: a contagem aguarda um horário permitido e o fim das exceções (as exceções continuam limitadas pela Duração Máxima de Exceção)."),
         [enum("DeadlinePrecedence", 0, [("DeadlineWins", 0, ("The deadline wins", "O prazo prevalece")),
                                          ("WindowsAndExceptionsFirst", 1, ("Windows and exceptions first", "Janelas e exceções primeiro"))],
               ("Precedence:", "Precedência:"))],
         consumer="PolicySettings.DeadlinePrecedence -> RebootEngine")

elements("WeekendBehavior", "Cat_Scheduling", ("Configure Weekend Behavior", "Configurar o Comportamento no Fim de Semana"),
         ("Normal treats Saturday and Sunday like other days. PauseReminders shows no reminders on weekends, and an automatic restart waits until Monday unless the deadline wins (Configure Deadline Precedence). When the first reminder of a cycle is due on a weekend it comes on Monday, and the minimum notice begins then. A final countdown is always shown.",
          "Normal trata sábado e domingo como os demais dias. PauseReminders não exibe lembretes no fim de semana, e uma reinicialização automática aguarda a segunda-feira, salvo se o prazo prevalecer (Configurar a Precedência do Prazo). Quando o primeiro lembrete de um ciclo cairia no fim de semana, ele vem na segunda-feira, e o aviso mínimo começa ali. Uma contagem final é sempre exibida."),
         [enum("WeekendBehavior", 0, [("Normal", 0, ("Normal", "Normal")), ("PauseReminders", 1, ("Pause reminders on weekends", "Pausar lembretes no fim de semana"))],
               ("Behavior:", "Comportamento:"))],
         consumer="PolicySettings.WeekendBehavior -> RebootEngine")

# ---------------------------------------------------------------- Exceptions
def _exc(name, value, default, en, pt, sen, spt, how_en, how_pt, reminders=False):
    """`reminders`: the agent also holds the reminders of that user while the condition is true."""
    hold = (" Reminders below the critical stage also wait.", " Os lembretes abaixo do estágio crítico também aguardam.") if reminders else ("", "")
    boolean(name, "Cat_Exceptions", value, default, (en, pt), (sen + " " + how_en, spt + " " + how_pt),
            ("The final countdown and the automatic restart wait while the condition is true, up to the time of Configure Maximum Exception Duration. At the absolute deadline they wait only when Configure Deadline Precedence is set to windows and exceptions first; by default the deadline wins." + hold[0],
             "A contagem final e a reinicialização automática aguardam enquanto a condição existir, até o tempo de Configurar a Duração Máxima de Exceção. No prazo absoluto só aguardam quando Configurar a Precedência do Prazo está em janelas e exceções primeiro; por padrão o prazo prevalece." + hold[1]),
            ("The condition is ignored.", "A condição é ignorada."),
            consumer="PolicySettings.%s -> ExceptionEvaluator" % value)

_exc("DeferDuringPresentation", "DeferDuringPresentation", 1, "Defer During Presentation", "Adiar Durante Apresentação",
     "Defers while the user is presenting.", "Adia enquanto o usuário apresenta.",
     "Detection: SHQueryUserNotificationState returns QUNS_PRESENTATION_MODE (Windows presentation settings or an app that turns presentation mode on). Full-screen slide shows are covered by Defer During Full Screen Applications.",
     "Detecção: SHQueryUserNotificationState retorna QUNS_PRESENTATION_MODE (configurações de apresentação do Windows ou um aplicativo que liga o modo de apresentação). Apresentações em tela cheia são cobertas por Adiar Durante Aplicativos em Tela Cheia.", reminders=True)
_exc("DeferDuringFullScreen", "DeferDuringFullScreen", 0, "Defer During Full Screen Applications", "Adiar Durante Aplicativos em Tela Cheia",
     "Defers while a full screen application is in the foreground.", "Adia enquanto um aplicativo em tela cheia está em primeiro plano.",
     "Detection: SHQueryUserNotificationState returns QUNS_BUSY or QUNS_RUNNING_D3D_FULL_SCREEN.",
     "Detecção: SHQueryUserNotificationState retorna QUNS_BUSY ou QUNS_RUNNING_D3D_FULL_SCREEN.", reminders=True)
_exc("DeferDuringMeetings", "DeferDuringMeetings", 1, "Defer During Active Meetings", "Adiar Durante Reuniões Ativas",
     "Defers while a meeting is likely in progress.", "Adia enquanto uma reunião provavelmente está em andamento.",
     "Heuristic: a known meeting app (Teams, Zoom, Webex) is using the microphone right now, according to the Windows microphone privacy records of the user (CapabilityAccessManager). The camera and other apps are not considered, and a meeting app that is open without using the microphone is not a meeting. No audio, video or screen content is captured.",
     "Heurística: um aplicativo de reunião conhecido (Teams, Zoom, Webex) está usando o microfone agora, segundo os registros de privacidade do microfone do usuário no Windows (CapabilityAccessManager). A câmera e outros aplicativos não são considerados, e um aplicativo de reunião aberto sem usar o microfone não é reunião. Nenhum conteúdo de áudio, vídeo ou tela é capturado.", reminders=True)
_exc("DeferDuringRemoteDesktop", "DeferDuringRdp", 0, "Defer During Remote Desktop Sessions", "Adiar Durante Sessões de Área de Trabalho Remota",
     "Defers while an active Remote Desktop session exists on the device.", "Adia enquanto existe uma sessão ativa de Área de Trabalho Remota no dispositivo.",
     "Detection: WTS session protocol of the active sessions.", "Detecção: protocolo WTS das sessões ativas.")
_exc("DeferOnBattery", "DeferOnBattery", 0, "Defer When Running On Battery", "Adiar Quando em Bateria",
     "Defers while the device runs on battery.", "Adia enquanto o dispositivo estiver na bateria.",
     "Detection: GetSystemPowerStatus.", "Detecção: GetSystemPowerStatus.")

elements("MinimumBatteryLevel", "Cat_Exceptions", ("Configure Minimum Battery Level", "Configurar o Nível Mínimo de Bateria"),
         ("When the device runs on battery below this percentage, the automatic restart is deferred (limited by Maximum Exception Duration and, by default, by the absolute deadline). 0 turns the check off. Used when Defer When Running On Battery is disabled.",
          "Quando o dispositivo está na bateria abaixo deste percentual, a reinicialização automática é adiada (limitada pela Duração Máxima de Exceção e, por padrão, pelo prazo absoluto). 0 desliga a verificação. Usado quando Adiar Quando em Bateria está desabilitada."),
         [dec("MinimumBatteryPercent", 20, 0, 100, ("Minimum battery (%):", "Bateria mínima (%):"))],
         consumer="PolicySettings.MinimumBatteryPercent -> ExceptionEvaluator")

_exc("DeferDuringCriticalApplications", "DeferDuringCriticalApps", 0, "Defer During Critical Applications", "Adiar Durante Aplicativos Críticos",
     "Defers while one of the processes in Configure Process Exclusion List is running in any session.",
     "Adia enquanto um dos processos de Configurar a Lista de Processos Excluídos estiver em execução em qualquer sessão.",
     "Detection: process names enumerated by the service.", "Detecção: nomes de processos enumerados pelo serviço.")

elements("ProcessExclusionList", "Cat_Exceptions", ("Configure Process Exclusion List", "Configurar a Lista de Processos Excluídos"),
         ("Comma-separated process names (with or without .exe) treated as critical applications. Names only; paths and wildcards are rejected.",
          "Nomes de processos separados por vírgula (com ou sem .exe) tratados como aplicativos críticos. Somente nomes; caminhos e curingas são rejeitados."),
         [text("CriticalProcesses", "", 1024, ("Processes:", "Processos:"), ("Example: sapgui.exe,obs64.exe", "Exemplo: sapgui.exe,obs64.exe"))],
         deps=("Defer During Critical Applications must be enabled.", "Adiar Durante Aplicativos Críticos precisa estar habilitada."),
         consumer="PolicySettings.CriticalProcesses -> ExceptionEvaluator")

elements("MaximumExceptionDuration", "Cat_Exceptions", ("Configure Maximum Exception Duration", "Configurar a Duração Máxima de Exceção"),
         ("Total time, per cycle, that exceptions (presentation, meeting, battery, RDP, critical applications, locked session, multiple users, Windows Installer) may defer the final countdown. When it is exhausted exceptions are ignored. At the absolute deadline they count only when Configure Deadline Precedence is set to windows and exceptions first. 0 disables all exceptions.",
          "Tempo total, por ciclo, em que as exceções (apresentação, reunião, bateria, RDP, aplicativos críticos, sessão bloqueada, múltiplos usuários, Windows Installer) podem adiar a contagem final. Esgotado, as exceções são ignoradas. No prazo absoluto elas só contam quando Configurar a Precedência do Prazo está em janelas e exceções primeiro. 0 desativa todas as exceções."),
         [dec("MaximumExceptionMinutes", 120, 0, 1440, ("Maximum (minutes):", "Máximo (minutos):"))],
         consumer="PolicySettings.MaximumExceptionMinutes -> RebootEngine")

elements("LockedSessionBehavior", "Cat_Exceptions", ("Configure Locked Session Behavior", "Configurar o Comportamento com Sessão Bloqueada"),
         ("ContinueCountdown lets the countdown end in a restart even if every user session is locked. DeferWhileLocked treats locked sessions as an exception (limited by Maximum Exception Duration and, by default, by the absolute deadline).",
          "ContinueCountdown permite que a contagem termine em reinicialização mesmo com todas as sessões bloqueadas. DeferWhileLocked trata a sessão bloqueada como exceção (limitada pela Duração Máxima de Exceção e, por padrão, pelo prazo absoluto)."),
         [enum("LockedSessionBehavior", 1, [("ContinueCountdown", 0, ("Continue the countdown", "Continuar a contagem")),
                                             ("DeferWhileLocked", 1, ("Defer while locked", "Adiar enquanto bloqueada"))],
               ("Behavior:", "Comportamento:"))],
         consumer="PolicySettings.LockedSessionBehavior -> ExceptionEvaluator")

elements("SharedDeviceBehavior", "Cat_Exceptions", ("Configure Shared Device Behavior", "Configurar o Comportamento em Dispositivo Compartilhado"),
         ("A device always has one counter. NotifyAllSessions notifies every interactive session (console and RDP); any user can snooze for the device. NotifyConsoleOnly notifies only the console session. DeferWhileMultipleUsers notifies everyone and defers the automatic restart while more than one user is signed in (limited by Maximum Exception Duration and, by default, by the absolute deadline).",
          "O dispositivo tem sempre um único contador. NotifyAllSessions notifica todas as sessões interativas (console e RDP); qualquer usuário pode adiar pelo dispositivo. NotifyConsoleOnly notifica só a sessão de console. DeferWhileMultipleUsers notifica todos e adia a reinicialização automática enquanto houver mais de um usuário conectado (limitado pela Duração Máxima de Exceção e, por padrão, pelo prazo absoluto)."),
         [enum("SharedDeviceBehavior", 0, [("NotifyAllSessions", 0, ("Notify all sessions", "Notificar todas as sessões")),
                                            ("NotifyConsoleOnly", 1, ("Notify the console session only", "Notificar só a sessão de console")),
                                            ("DeferWhileMultipleUsers", 2, ("Defer while multiple users are signed in", "Adiar com múltiplos usuários conectados"))],
               ("Behavior:", "Comportamento:"))],
         consumer="PolicySettings.SharedDeviceBehavior -> RebootWorker (session eligibility), ExceptionEvaluator")

# ---------------------------------------------------------------- User Experience
elements("DialogContent", "Cat_UX", ("Configure Dialog Content", "Configurar o Conteúdo da Janela"),
         ("Selects which information blocks the dialog shows.", "Seleciona os blocos de informação exibidos na janela."),
         [check("ShowCompanyName", 1, ("Show company name", "Exibir o nome da empresa")),
          check("ShowUptime", 1, ("Show time since last restart", "Exibir o tempo desde a última reinicialização")),
          check("ShowDeadline", 1, ("Show deadline", "Exibir o prazo")),
          check("ShowRemainingSnoozes", 1, ("Show remaining snoozes", "Exibir os adiamentos restantes")),
          check("ShowSupportLink", 1, ("Show support link, phone and e-mail", "Exibir link, telefone e e-mail de suporte")),
          check("ShowProgressBar", 1, ("Show progress bar", "Exibir a barra de progresso"))],
         consumer="PolicySettings.Show* -> ReminderWindow")

boolean("RestartConfirmation", "Cat_UX", "ConfirmRestartNow", 1,
        ("Require Restart Now Confirmation", "Exigir Confirmação do Reiniciar Agora"),
        ("Asks the user to confirm before Restart now restarts the device, reminding them to save their work. When other people are signed in to the same computer, the question is always asked and says that their sessions end too.",
         "Pede confirmação antes que Reiniciar agora reinicie o dispositivo, lembrando de salvar o trabalho. Quando outras pessoas estão conectadas ao mesmo computador, a pergunta é sempre feita e avisa que as sessões delas também terminam."),
        ("A confirmation is shown.", "Uma confirmação é exibida."),
        ("Restart now acts immediately, unless other people are signed in.", "Reiniciar agora age imediatamente, a menos que outras pessoas estejam conectadas."),
        consumer="PolicySettings.ConfirmRestartNow -> ReminderWindow")

boolean("UiAutoRestore", "Cat_UX", "UiAutoRestore", 1,
        ("Restore Notification Agent Automatically", "Restaurar o Agente de Notificação Automaticamente"),
        ("During the final countdown the agent shows the window again (within about a minute) when the user closed it or it was minimized, as Configure Final Countdown Visibility allows. Independently of this setting, the service starts the notification agent in each eligible session and starts it again if it exits while a reminder is due.",
         "Durante a contagem final o agente mostra a janela de novo (em cerca de um minuto) quando o usuário a fechou ou ela foi minimizada, conforme Configurar a Visibilidade da Contagem Final permitir. Independentemente desta configuração, o serviço inicia o agente de notificação em cada sessão elegível e o inicia de novo se ele terminar enquanto houver lembrete pendente."),
        ("The final countdown window is shown again when hidden.", "A janela da contagem final volta quando ocultada."),
        ("Once hidden (when allowed), the final countdown window stays hidden; the notification area icon still opens it.", "Uma vez ocultada (quando permitido), a janela da contagem final continua oculta; o ícone da área de notificação ainda a abre."),
        consumer="PolicySettings.UiAutoRestore -> AgentController, ReminderWindow")

# ---------------------------------------------------------------- Windows Update Integration
boolean("DetectPendingRestart", "Cat_WindowsUpdate", "DetectPendingRestart", 1,
        ("Detect Windows Update Pending Restart", "Detectar Reinicialização Pendente do Windows Update"),
        ("Checks whether Windows needs a restart to finish updates. Reliable signals: Microsoft.Update.SystemInfo.RebootRequired (Windows Update Agent API) and the Component Based Servicing RebootPending key. PendingFileRenameOperations is only written to the service log and never counts.",
         "Verifica se o Windows precisa reiniciar para concluir atualizações. Sinais confiáveis: Microsoft.Update.SystemInfo.RebootRequired (API do Windows Update Agent) e a chave RebootPending do Component Based Servicing. PendingFileRenameOperations só é gravado no log do serviço e nunca conta."),
        ("The pending state is detected, shown in messages and used by Configure Pending Restart Notification.",
         "O estado pendente é detectado, exibido nas mensagens e usado por Configurar a Notificação de Reinicialização Pendente."),
        ("Pending updates are ignored.", "Atualizações pendentes são ignoradas."),
        consumer="PolicySettings.DetectPendingRestart -> PendingRestartDetector")

boolean("CoordinateRestartRequests", "Cat_WindowsUpdate", "CoordinateRestartRequests", 1,
        ("Coordinate With Existing Restart Requests", "Coordenar com Solicitações de Reinicialização Existentes"),
        ("Avoids conflicts with other restart sources. The solution never requests a restart while Windows is already shutting down, uses SHUTDOWN_INSTALL_UPDATES when updates are pending so the restart also installs them, and never cancels restarts started by Windows Update, Intune, Configuration Manager or other tools.",
         "Evita conflitos com outras origens de reinicialização. A solução nunca solicita reinicialização enquanto o Windows já está desligando, usa SHUTDOWN_INSTALL_UPDATES quando há atualizações pendentes para que a reinicialização também as instale, e nunca cancela reinicializações do Windows Update, Intune, Configuration Manager ou outras ferramentas."),
        ("Coordination is applied.", "A coordenação é aplicada."),
        ("The restart is requested without the install-updates flag (the other protections always apply).",
         "A reinicialização é solicitada sem o sinalizador de instalar atualizações (as demais proteções sempre se aplicam)."),
        consumer="PolicySettings.CoordinateRestartRequests -> RebootEngine, RestartExecutor")

elements("PendingRestartNotification", "Cat_WindowsUpdate", ("Configure Pending Restart Notification", "Configurar a Notificação de Reinicialização Pendente"),
         ("KeepUptimeCycle: a pending restart is only mentioned in the messages. AdvanceCycle: the warning phase starts immediately and the deadline becomes the earlier of the uptime deadline and Configure Pending Restart Deadline.",
          "KeepUptimeCycle: a reinicialização pendente só é mencionada nas mensagens. AdvanceCycle: a fase de aviso começa imediatamente e o prazo passa a ser o menor entre o prazo de uptime e Configurar o Prazo da Reinicialização Pendente."),
         [enum("PendingRestartNotification", 0, [("KeepUptimeCycle", 0, ("Keep the uptime cycle", "Manter o ciclo de uptime")),
                                                  ("AdvanceCycle", 1, ("Advance notifications and deadline", "Antecipar notificações e prazo"))],
               ("Behavior:", "Comportamento:"))],
         deps=("Detect Windows Update Pending Restart must be enabled.", "Detectar Reinicialização Pendente do Windows Update precisa estar habilitada."),
         consumer="PolicySettings.PendingRestartNotification -> DeadlineCalculator")

elements("PendingRestartDeadline", "Cat_WindowsUpdate", ("Configure Pending Restart Deadline", "Configurar o Prazo da Reinicialização Pendente"),
         ("Hours after a pending restart is first detected until the deadline, when AdvanceCycle is selected. Minimum notice and grace periods still apply.",
          "Horas após a primeira detecção da reinicialização pendente até o prazo, quando AdvanceCycle está selecionado. O aviso mínimo e as carências continuam valendo."),
         [dec("PendingRestartDeadlineHours", 72, 1, 720, ("Deadline (hours):", "Prazo (horas):"))],
         deps=("Configure Pending Restart Notification must be AdvanceCycle.", "Configurar a Notificação de Reinicialização Pendente precisa estar em AdvanceCycle."),
         consumer="PolicySettings.PendingRestartDeadlineHours -> DeadlineCalculator")

boolean("PreventDuplicateNotifications", "Cat_WindowsUpdate", "PreventDuplicateNotifications", 1,
        ("Prevent Duplicate Restart Notifications", "Evitar Notificações de Reinicialização Duplicadas"),
        ("Shows one reminder at a time: a new toast replaces the previous one instead of stacking, and when the dialog is shown the toast is skipped (except in ToastAndDialog mode). Pending updates are mentioned in the same reminder. Windows Update's own notifications are controlled by Windows and are not suppressed.",
         "Mostra um lembrete por vez: um novo toast substitui o anterior em vez de empilhar e, quando a janela é exibida, o toast é omitido (exceto no modo ToastAndDialog). Atualizações pendentes são citadas no mesmo lembrete. As notificações próprias do Windows Update são controladas pelo Windows e não são suprimidas."),
        ("One reminder at a time.", "Um lembrete por vez."),
        ("Toasts may stack and a toast may be shown together with the dialog.", "Toasts podem se acumular e um toast pode aparecer junto com a janela."),
        consumer="PolicySettings.PreventDuplicateNotifications -> AgentController, ToastService")

# ---------------------------------------------------------------- Logging and Diagnostics
elements("LogLevel", "Cat_Logging", ("Configure Log Level", "Configurar o Nível de Log"),
         ("Minimum severity written to the log files.", "Severidade mínima gravada nos arquivos de log."),
         [enum("LogLevel", 2, [("Error", 0, ("Error", "Erro")), ("Warning", 1, ("Warning", "Aviso")),
                                ("Information", 2, ("Information", "Informação")), ("Verbose", 3, ("Verbose", "Detalhado"))],
               ("Level:", "Nível:"))],
         consumer="PolicySettings.LogLevel -> CmTraceLog")

elements("LogLocation", "Cat_Logging", ("Configure Log Location", "Configurar o Local dos Logs"),
         ("IntuneLogsWithFallback writes to C:\\ProgramData\\Microsoft\\IntuneManagementExtension\\Logs when that folder exists and is writable by the service, otherwise to the product folder. ProductFolder always writes to C:\\ProgramData\\Jornada365\\RebootManager\\Logs. Folder permissions are never changed.",
          "IntuneLogsWithFallback grava em C:\\ProgramData\\Microsoft\\IntuneManagementExtension\\Logs quando a pasta existe e é gravável pelo serviço; caso contrário, na pasta do produto. ProductFolder grava sempre em C:\\ProgramData\\Jornada365\\RebootManager\\Logs. As permissões das pastas nunca são alteradas."),
         [enum("LogLocation", 0, [("IntuneLogsWithFallback", 0, ("Intune logs folder with fallback", "Pasta de logs do Intune com contingência")),
                                   ("ProductFolder", 1, ("Product folder", "Pasta do produto"))],
               ("Location:", "Local:"))],
         consumer="PolicySettings.LogLocation -> CmTraceLog")

elements("LogRetention", "Cat_Logging", ("Configure Log Retention", "Configurar a Retenção dos Logs"),
         ("Days that rotated log files are kept.", "Dias em que os logs rotacionados são mantidos."),
         [dec("LogRetentionDays", 30, 1, 365, ("Retention (days):", "Retenção (dias):"))],
         consumer="PolicySettings.LogRetentionDays -> CmTraceLog")

elements("MaximumLogSize", "Cat_Logging", ("Configure Maximum Log Size", "Configurar o Tamanho Máximo do Log"),
         ("Size, in MB, at which a log file is rotated.", "Tamanho, em MB, em que um log é rotacionado."),
         [dec("MaxLogSizeMB", 5, 1, 100, ("Size (MB):", "Tamanho (MB):"))],
         consumer="PolicySettings.MaxLogSizeMB -> CmTraceLog")

boolean("EnableEventLog", "Cat_Logging", "EventLogEnabled", 1,
        ("Enable Windows Event Logging", "Habilitar o Log de Eventos do Windows"),
        ("Writes the main events (see Logs and Event IDs) to the Application log with the source Jornada365-RebootManager.",
         "Grava os principais eventos (veja Logs e IDs de Eventos) no log Aplicativo com a origem Jornada365-RebootManager."),
        ("Events are written.", "Os eventos são gravados."), ("Only log files are written.", "Somente os arquivos de log são gravados."),
        consumer="PolicySettings.EventLogEnabled -> EventLogSink")

boolean("EnableDiagnosticMode", "Cat_Logging", "DiagnosticMode", 0,
        ("Enable Diagnostic Mode", "Habilitar o Modo de Diagnóstico"),
        ("Forces the Verbose level, logs every IPC request and writes a snapshot of each decision to Diagnostics\\last-decision.json. Turn it off after troubleshooting.",
         "Força o nível Detalhado, registra cada requisição IPC e grava um retrato de cada decisão em Diagnostics\\last-decision.json. Desligue após a investigação."),
        ("Diagnostic mode is on.", "O modo de diagnóstico está ligado."), ("Normal logging.", "Log normal."),
        consumer="PolicySettings.DiagnosticMode -> RebootWorker, CmTraceLog")

boolean("LocalComplianceReporting", "Cat_Logging", "ComplianceReporting", 1,
        ("Enable Local Compliance Reporting", "Habilitar o Relatório Local de Conformidade"),
        ("Publishes the cycle status (state, uptime, deadline, snoozes, compliance) under HKLM\\SOFTWARE\\Jornada365\\RebootManager\\Status for Intune Remediations and Custom Compliance. Nothing is sent outside the device.",
         "Publica o status do ciclo (estado, uptime, prazo, adiamentos, conformidade) em HKLM\\SOFTWARE\\Jornada365\\RebootManager\\Status para Remediations e Custom Compliance do Intune. Nada é enviado para fora do dispositivo."),
        ("The status key is updated after each evaluation.", "A chave de status é atualizada a cada avaliação."),
        ("The status key is removed; compliance scripts fall back to the Windows uptime.", "A chave de status é removida; os scripts de conformidade usam o uptime do Windows."),
        consumer="PolicySettings.ComplianceReporting -> StatusPublisher")

# ---------------------------------------------------------------- Advanced Settings
elements("StageThresholds", "Cat_Advanced", ("Configure Visual Stage Thresholds", "Configurar os Limites dos Estágios Visuais"),
         ("Time to the deadline at which reminders change from Normal to Warning and from Warning to Critical. A reminder is also Critical when no snooze is left.",
          "Tempo até o prazo em que os lembretes passam de Normal para Warning e de Warning para Critical. Um lembrete também é Critical quando não resta adiamento."),
         [dec("WarningStageHours", 24, 1, 168, ("Warning when deadline is within (hours):", "Warning quando o prazo estiver a (horas):")),
          dec("CriticalStageHours", 4, 1, 48, ("Critical when deadline is within (hours):", "Critical quando o prazo estiver a (horas):"))],
         consumer="PolicySettings.WarningStageHours, CriticalStageHours -> StageResolver")

elements("BootTimeTolerance", "Cat_Advanced", ("Configure Boot Time Tolerance", "Configurar a Tolerância do Horário de Boot"),
         ("Largest difference between two calculated boot times that still counts as the same boot. It absorbs clock synchronization. A new boot is recognized by the identity of the running kernel; this tolerance decides only when that identity is not available.",
          "Maior diferença entre dois horários de boot calculados que ainda conta como o mesmo boot. Absorve a sincronização do relógio. Um novo boot é reconhecido pela identidade do kernel em execução; esta tolerância só decide quando essa identidade não está disponível."),
         [dec("BootTimeToleranceSeconds", 120, 30, 900, ("Tolerance (seconds):", "Tolerância (segundos):"))],
         consumer="PolicySettings.BootTimeToleranceSeconds -> BootTracker")

elements("IpcRateLimit", "Cat_Advanced", ("Configure IPC Rate Limit", "Configurar o Limite de Requisições IPC"),
         ("Maximum requests per minute that one client process may send to the service. Excess requests are rejected and logged.",
          "Máximo de requisições por minuto que um processo cliente pode enviar ao serviço. O excesso é rejeitado e registrado."),
         [dec("IpcMaxRequestsPerMinute", 60, 10, 600, ("Requests per minute:", "Requisições por minuto:"))],
         consumer="PolicySettings.IpcMaxRequestsPerMinute -> PipeServer")


# ---------------------------------------------------------------- Reference profiles (section 21)
# Values are registry value names -> data. Anything omitted keeps the product default.
_enforce = {"AuditMode": 0, "ManagementMode": 2, "MandatoryRestart": 1}
PROFILES = {
    "Audit": dict(desc=("Monitoring only, to measure impact before enforcing.", "Somente monitoramento, para medir o impacto antes de impor."),
                  values={"Enabled": 1, "AuditMode": 1, "ManagementMode": 0, "MaximumUptimeHours": 168, "WarningThresholdHours": 120}),
    "Relaxed": dict(desc=("14 days, first reminder after 10 days, six snoozes.", "14 dias, primeiro aviso após 10 dias, seis adiamentos."),
                    values={**_enforce, "MaximumUptimeHours": 336, "WarningThresholdHours": 240, "SnoozeSequence": "1440,720,480,240,120,60",
                            "MaximumSnoozes": 6, "FinalCountdownMinutes": 30}),
    "Balanced": dict(desc=("7 days, first reminder after 5 days, five snoozes.", "7 dias, primeiro aviso após 5 dias, cinco adiamentos."),
                     values={**_enforce, "MaximumUptimeHours": 168, "WarningThresholdHours": 120, "SnoozeSequence": "480,240,120,60,30",
                             "MaximumSnoozes": 5, "FinalCountdownMinutes": 15}),
    "Strict": dict(desc=("5 days, first reminder after 4 days, four snoozes.", "5 dias, primeiro aviso após 4 dias, quatro adiamentos."),
                   values={**_enforce, "MaximumUptimeHours": 120, "WarningThresholdHours": 96, "SnoozeSequence": "240,120,60,30",
                           "MaximumSnoozes": 4, "FinalCountdownMinutes": 15}),
    "Critical": dict(desc=("3 days, first reminder after 2 days, three snoozes.", "3 dias, primeiro aviso após 2 dias, três adiamentos."),
                     values={**_enforce, "MaximumUptimeHours": 72, "WarningThresholdHours": 48, "SnoozeSequence": "120,60,30",
                             "MaximumSnoozes": 3, "FinalCountdownMinutes": 10, "MinimumNoticeHours": 2}),
    "NotificationOnly": dict(desc=("Reminders only, never restarts automatically.", "Somente lembretes, nunca reinicia automaticamente."),
                             values={"AuditMode": 0, "ManagementMode": 1, "MandatoryRestart": 0, "MaximumUptimeHours": 168,
                                     "WarningThresholdHours": 120, "SnoozeSequence": "480,240,120,60,30", "MaximumSnoozes": 5}),
    "SharedDevices": dict(desc=("Shared computers: one counter, all sessions notified, restarts in a night window.",
                                "Computadores compartilhados: um contador, todas as sessões notificadas, reinicialização em janela noturna."),
                          values={**_enforce, "MaximumUptimeHours": 168, "WarningThresholdHours": 120, "SnoozeSequence": "240,120,60",
                                  "MaximumSnoozes": 3, "FinalCountdownMinutes": 15, "SharedDeviceBehavior": 2,
                                  "MaintenanceWindowEnabled": 1, "AllowedDays": "Mon,Tue,Wed,Thu,Fri,Sat,Sun",
                                  "MaintenanceStartTime": "22:00", "MaintenanceEndTime": "05:00", "NoUserBehavior": 0,
                                  "DeadlinePrecedence": 1}),
}
