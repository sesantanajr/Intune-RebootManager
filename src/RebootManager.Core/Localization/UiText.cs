using System.Globalization;

namespace RebootManager.Core.Localization;

/// <summary>Built-in interface text in English (United States) and Portuguese (Brazil). Administrators override the main messages and
/// button labels through policy; everything else comes from here. Templates may use the message variables ({UptimeDays}, {Deadline}...).</summary>
public static class UiText
{
    public const string English = "en-US";
    public const string Portuguese = "pt-BR";

    private static readonly Dictionary<string, (string En, string Pt)> Text = new(StringComparer.Ordinal)
    {
        ["AppName"] = ("Reboot Manager", "Reboot Manager"),
        ["Title.Normal"] = ("Restart recommended", "Reinicialização recomendada"),
        ["Title.Warning"] = ("Please restart your computer", "Reinicie o computador"),
        ["Title.Critical"] = ("Restart required", "Reinicialização obrigatória"),
        ["Title.FinalCountdown"] = ("Your computer will restart soon", "O computador será reiniciado em breve"),
        ["Message.Normal"] = (
            "Your computer has been running for {UptimeDays} days without a restart. Restart when convenient to finish updates and keep it running well.",
            "O computador está ligado há {UptimeDays} dias sem reiniciar. Reinicie quando for conveniente para concluir atualizações e manter o bom funcionamento."),
        ["Message.Normal.Hours"] = (
            "Your computer has been running for {UptimeHours} hours without a restart. Restart when convenient to finish updates and keep it running well.",
            "O computador está ligado há {UptimeHours} horas sem reiniciar. Reinicie quando for conveniente para concluir atualizações e manter o bom funcionamento."),
        ["Message.Warning"] = (
            "Your computer needs a restart. Save your work and restart before {Deadline}.",
            "O computador precisa ser reiniciado. Salve seu trabalho e reinicie antes de {Deadline}."),
        ["Message.Critical.Automatic"] = (
            "Your computer will restart automatically at {Deadline}. Save your work and restart now to choose the moment yourself.",
            "O computador será reiniciado automaticamente em {Deadline}. Salve seu trabalho e reinicie agora para escolher o momento."),
        ["Message.Critical.NotifyOnly"] = (
            "Your computer is overdue for a restart. Save your work and restart as soon as possible.",
            "O computador está com a reinicialização atrasada. Salve seu trabalho e reinicie assim que possível."),
        ["Message.FinalCountdown"] = (
            "Your computer will restart in {Countdown}. Save your work and close your apps now.",
            "O computador será reiniciado em {Countdown}. Salve seu trabalho e feche os aplicativos agora."),
        ["Message.Announcement"] = (
            "Your computer will restart automatically at {0}. Save your work and close your apps now.",
            "O computador será reiniciado automaticamente em {0}. Salve seu trabalho e feche os aplicativos agora."),
        ["Label.Uptime"] = ("Time since last restart", "Tempo desde a última reinicialização"),
        ["Label.Deadline"] = ("Restart deadline", "Prazo para reiniciar"),
        ["Label.Snoozes"] = ("Postponements left", "Adiamentos restantes"),
        ["Label.Unlimited"] = ("No limit", "Sem limite"),
        ["Label.NoDeadline"] = ("No automatic restart", "Sem reinicialização automática"),
        ["Label.Countdown"] = ("Restarting in", "Reiniciando em"),
        ["Label.SnoozedUntil"] = ("Postponed until {0}", "Adiado até {0}"),
        ["Label.ScheduledFor"] = ("Restart scheduled for {0}", "Reinicialização agendada para {0}"),
        ["Label.LastSnooze"] = (
            "This is the last postponement. When it ends, your computer restarts after a countdown.",
            "Este é o último adiamento. Quando ele terminar, o computador será reiniciado após uma contagem regressiva."),
        ["Label.PendingUpdates"] = ("Windows updates are waiting for this restart.", "Atualizações do Windows aguardam esta reinicialização."),
        ["Label.Deferred"] = ("Automatic restart on hold: {0}", "Reinicialização automática em espera: {0}"),
        ["Label.Contact"] = ("Support: {0}", "Suporte: {0}"),
        ["Label.Preview"] = ("Preview: sample data, no restart will happen", "Pré-visualização: dados de exemplo, nenhuma reinicialização ocorrerá"),
        ["Button.RestartNow"] = ("Restart now", "Reiniciar agora"),
        ["Button.Snooze"] = ("Remind me later", "Lembrar mais tarde"),
        ["Button.SnoozeFor"] = ("Postpone {0}", "Adiar {0}"),
        ["Button.Schedule"] = ("Schedule", "Agendar"),
        ["Button.CancelSchedule"] = ("Cancel schedule", "Cancelar agendamento"),
        ["Button.Support"] = ("Get help", "Obter ajuda"),
        ["Button.Close"] = ("Close", "Fechar"),
        ["Button.Ok"] = ("OK", "OK"),
        ["Button.Cancel"] = ("Cancel", "Cancelar"),
        ["Button.Open"] = ("Open", "Abrir"),
        ["Confirm.Title"] = ("Restart now?", "Reiniciar agora?"),
        ["Confirm.Text"] = ("Save your work first. Open apps will be asked to close.", "Salve seu trabalho antes. Os aplicativos abertos serão solicitados a fechar."),
        ["Confirm.TextOthers"] = (
            "Other people are signed in to this computer. Restarting ends their sessions too, and they can lose unsaved work. Save your own work first.",
            "Outras pessoas estão conectadas a este computador. Reiniciar encerra também as sessões delas, e elas podem perder trabalho não salvo. Salve o seu trabalho antes."),
        ["Schedule.Title"] = ("Schedule the restart", "Agendar a reinicialização"),
        ["Schedule.Text"] = ("Choose when your computer should restart. The time must be before the deadline.", "Escolha quando o computador deve reiniciar. O horário precisa ser anterior ao prazo."),
        ["Snooze.Choose"] = ("Postpone for", "Adiar por"),
        ["Tray.Open"] = ("Open restart reminder", "Abrir lembrete de reinicialização"),
        ["Tray.RestartNow"] = ("Restart now...", "Reiniciar agora..."),
        ["Tray.Tooltip"] = ("{0}: restart needed", "{0}: reinicialização necessária"),
        ["Result.Snoozed"] = ("Reminder postponed.", "Lembrete adiado."),
        ["Result.Scheduled"] = ("Restart scheduled.", "Reinicialização agendada."),
        ["Result.Restarting"] = ("Restart requested. Windows is closing your apps.", "Reinicialização solicitada. O Windows está fechando os aplicativos."),
        ["Result.ScheduleCancelled"] = ("Scheduled restart cancelled.", "Agendamento cancelado."),
        ["Result.NotRestarted"] = (
            "The restart did not happen. An app may have stopped it. Save your work, close your apps and try again.",
            "A reinicialização não aconteceu. Um aplicativo pode ter impedido. Salve seu trabalho, feche os aplicativos e tente de novo."),
        ["Result.Rejected"] = ("The request was not accepted: {0}", "A solicitação não foi aceita: {0}"),
        ["Rejected.NotAllowed"] = ("This option is not available at the moment.", "Esta opção não está disponível no momento."),
        ["Rejected.AlreadySnoozed"] = ("The reminder is already postponed.", "O lembrete já está adiado."),
        ["Rejected.NoSnoozeLeft"] = ("There are no postponements left.", "Não há mais adiamentos disponíveis."),
        ["Rejected.InvalidDuration"] = ("This postponement is no longer available. Choose another one.", "Este adiamento não está mais disponível. Escolha outro."),
        ["Rejected.InvalidTime"] = (
            "This time is no longer available. Choose a time at least 15 minutes from now and before the deadline.",
            "Este horário não está mais disponível. Escolha um horário a pelo menos 15 minutos de agora e antes do prazo."),
        ["Rejected.CountdownActive"] = ("The restart can no longer be postponed. Save your work now.", "A reinicialização não pode mais ser adiada. Salve seu trabalho agora."),
        ["Rejected.RateLimited"] = ("Too many requests in a short time. Wait a minute and try again.", "Muitas solicitações em pouco tempo. Aguarde um minuto e tente de novo."),
        ["Rejected.Busy"] = ("The service is busy and did nothing. Try again in a minute.", "O serviço está ocupado e não fez nada. Tente de novo em um minuto."),
        ["Rejected.Denied"] = ("This session cannot control the restart of this computer.", "Esta sessão não pode controlar a reinicialização deste computador."),
        ["Rejected.RestartRefused"] = (
            "Windows did not accept the restart: {0}. Save your work and restart from the Start menu.",
            "O Windows não aceitou a reinicialização: {0}. Salve seu trabalho e reinicie pelo menu Iniciar."),
        ["Error.Service"] = ("The Reboot Manager service is not available. Try again in a few minutes.", "O serviço do Reboot Manager não está disponível. Tente novamente em alguns minutos."),
        ["Reason.Presentation"] = ("presentation in progress", "apresentação em andamento"),
        ["Reason.Meeting"] = ("meeting in progress", "reunião em andamento"),
        ["Reason.FullScreen"] = ("full-screen app", "aplicativo em tela cheia"),
        ["Reason.OnBattery"] = ("running on battery", "funcionando na bateria"),
        ["Reason.LowBattery"] = ("low battery", "bateria fraca"),
        ["Reason.RemoteDesktop"] = ("remote desktop session", "sessão de área de trabalho remota"),
        ["Reason.SessionLocked"] = ("session locked", "sessão bloqueada"),
        ["Reason.MultipleUsers"] = ("several users signed in", "vários usuários conectados"),
        ["Reason.WindowsInstaller"] = ("an installation is running", "uma instalação está em andamento"),
        ["Reason.CriticalApplication"] = ("critical app running: {0}", "aplicativo crítico em execução: {0}"),
        ["Reason.MaintenanceWindow"] = ("waiting for the maintenance window", "aguardando a janela de manutenção"),
        ["Reason.ActiveHours"] = ("waiting until active hours end", "aguardando o fim do horário ativo"),
        ["Reason.Weekend"] = ("waiting for a weekday", "aguardando um dia útil"),
        ["Reason.RebootLoopProtection"] = ("paused after several recent restarts", "pausada após várias reinicializações recentes"),
        ["Reason.WaitingForUserSession"] = ("waiting for a user to sign in", "aguardando um usuário entrar"),
        ["Reason.SystemShuttingDown"] = ("Windows is already shutting down", "o Windows já está desligando"),
        ["Reason.BootInformationUnavailable"] = ("Windows has not reported its last start yet", "o Windows ainda não informou a última inicialização"),
        ["Reason.Other"] = ("{0}", "{0}"),
        ["Duration.Days"] = ("{0} d {1} h", "{0} d {1} h"),
        ["Duration.Hours"] = ("{0} h {1} min", "{0} h {1} min"),
        ["Duration.Minutes"] = ("{0} min", "{0} min"),
        ["Duration.Seconds"] = ("{0}:{1:00}", "{0}:{1:00}"),
        ["Snooze.Minutes"] = ("{0} minutes", "{0} minutos"),
        ["Snooze.Hours"] = ("{0} hours", "{0} horas"),
        ["Snooze.Hour"] = ("1 hour", "1 hora"),
        ["Snooze.Day"] = ("1 day", "1 dia"),
    };

    public static IReadOnlyCollection<string> Keys => Text.Keys;

    /// <summary>Resolves the policy language (Auto, EnUs, PtBr) to a supported culture name.</summary>
    public static string ResolveLanguage(string policyLanguage, CultureInfo uiCulture) => policyLanguage switch
    {
        "EnUs" => English,
        "PtBr" => Portuguese,
        _ => uiCulture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase) ? Portuguese : English,
    };

    /// <summary>Turns an engine deferral code ("Exception:Meeting,OnBattery", "MaintenanceWindow",
    /// "CriticalApplication:app.exe") into user-facing text. Unknown codes are shown as they are.</summary>
    public static string DeferralReason(string code, string language)
    {
        var body = code.StartsWith("Exception:", StringComparison.Ordinal) ? code["Exception:".Length..] : code;
        var parts = body.SplitTrimmed(removeEmpty: true).Select(part =>
        {
            var colon = part.IndexOf(':');
            var kind = colon < 0 ? part : part[..colon];
            var arg = colon < 0 ? "" : part[(colon + 1)..];
            return Text.ContainsKey("Reason." + kind) ? Format("Reason." + kind, language, arg) : Format("Reason.Other", language, part);
        });
        return string.Join("; ", parts);
    }

    public static string Get(string key, string language)
    {
        if (!Text.TryGetValue(key, out var t))
        {
            return key;
        }

        return language == Portuguese ? t.Pt : t.En;
    }

    public static string Format(string key, string language, params object[] args) =>
        string.Format(CultureInfo.GetCultureInfo(language), Get(key, language), args);

    /// <summary>Compact duration such as "2 d 4 h", "3 h 05 min", "12 min" or "4:09" (under ten minutes, for countdowns).</summary>
    public static string Duration(TimeSpan span, string language, bool countdown = false)
    {
        if (span < TimeSpan.Zero)
        {
            span = TimeSpan.Zero;
        }

        if (countdown && span < TimeSpan.FromMinutes(10))
        {
            return Format("Duration.Seconds", language, (int)span.TotalMinutes, span.Seconds);
        }

        if (span.TotalDays >= 1)
        {
            return Format("Duration.Days", language, (int)span.TotalDays, span.Hours);
        }

        if (span.TotalHours >= 1)
        {
            return Format("Duration.Hours", language, (int)span.TotalHours, span.Minutes.ToString("00", CultureInfo.InvariantCulture));
        }

        return Format("Duration.Minutes", language, Math.Max(countdown ? 1 : 0, (int)Math.Ceiling(span.TotalMinutes)));
    }

    /// <summary>Label for a snooze option ("30 minutes", "1 hour", "4 hours", "1 day").</summary>
    public static string SnoozeOption(int minutes, string language) => minutes switch
    {
        1440 => Get("Snooze.Day", language),
        60 => Get("Snooze.Hour", language),
        >= 120 when minutes % 60 == 0 => Format("Snooze.Hours", language, minutes / 60),
        _ => Format("Snooze.Minutes", language, minutes),
    };

    /// <summary>Short local date and time in the interface culture.</summary>
    public static string DateTimeShort(DateTime utc, string language, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
        var culture = CultureInfo.GetCultureInfo(language);
        return local.ToString(culture.DateTimeFormat.ShortDatePattern + " " + culture.DateTimeFormat.ShortTimePattern, culture);
    }
}
