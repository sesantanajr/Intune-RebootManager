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
        ["Label.Uptime"] = ("Time since last restart", "Tempo desde a última reinicialização"),
        ["Label.Deadline"] = ("Restart deadline", "Prazo para reiniciar"),
        ["Label.Snoozes"] = ("Postponements left", "Adiamentos restantes"),
        ["Label.Unlimited"] = ("No limit", "Sem limite"),
        ["Label.NoDeadline"] = ("No automatic restart", "Sem reinicialização automática"),
        ["Label.Countdown"] = ("Restarting in", "Reiniciando em"),
        ["Label.SnoozedUntil"] = ("Postponed until {0}", "Adiado até {0}"),
        ["Label.ScheduledFor"] = ("Restart scheduled for {0}", "Reinicialização agendada para {0}"),
        ["Label.PendingUpdates"] = ("Windows updates are waiting for this restart.", "Atualizações do Windows aguardam esta reinicialização."),
        ["Label.Deferred"] = ("Automatic restart on hold: {0}", "Reinicialização automática em espera: {0}"),
        ["Label.Preview"] = ("Preview: sample data, no restart will happen", "Pré-visualização: dados de exemplo, nenhuma reinicialização ocorrerá"),
        ["Button.RestartNow"] = ("Restart now", "Reiniciar agora"),
        ["Button.Snooze"] = ("Remind me later", "Lembrar mais tarde"),
        ["Button.SnoozeFor"] = ("Postpone {0}", "Adiar {0}"),
        ["Button.Schedule"] = ("Schedule", "Agendar"),
        ["Button.Support"] = ("Get help", "Obter ajuda"),
        ["Button.Close"] = ("Close", "Fechar"),
        ["Button.Ok"] = ("OK", "OK"),
        ["Button.Cancel"] = ("Cancel", "Cancelar"),
        ["Button.Open"] = ("Open", "Abrir"),
        ["Confirm.Title"] = ("Restart now?", "Reiniciar agora?"),
        ["Confirm.Text"] = ("Save your work first. Open apps will be asked to close.", "Salve seu trabalho antes. Os aplicativos abertos serão solicitados a fechar."),
        ["Schedule.Title"] = ("Schedule the restart", "Agendar a reinicialização"),
        ["Schedule.Text"] = ("Choose when your computer should restart. The time must be before the deadline.", "Escolha quando o computador deve reiniciar. O horário precisa ser anterior ao prazo."),
        ["Snooze.Choose"] = ("Postpone for", "Adiar por"),
        ["Tray.Open"] = ("Open restart reminder", "Abrir lembrete de reinicialização"),
        ["Tray.RestartNow"] = ("Restart now...", "Reiniciar agora..."),
        ["Tray.Tooltip"] = ("{0}: restart needed", "{0}: reinicialização necessária"),
        ["Result.Snoozed"] = ("Reminder postponed.", "Lembrete adiado."),
        ["Result.Scheduled"] = ("Restart scheduled.", "Reinicialização agendada."),
        ["Result.Restarting"] = ("Restart requested. Windows is closing your apps.", "Reinicialização solicitada. O Windows está fechando os aplicativos."),
        ["Result.Rejected"] = ("The request was not accepted: {0}", "A solicitação não foi aceita: {0}"),
        ["Error.Service"] = ("The Reboot Manager service is not available. Try again in a few minutes.", "O serviço do Reboot Manager não está disponível. Tente novamente em alguns minutos."),
        ["Reason.Presentation"] = ("presentation in progress", "apresentação em andamento"),
        ["Reason.Meeting"] = ("meeting in progress", "reunião em andamento"),
        ["Reason.FullScreen"] = ("full-screen app", "aplicativo em tela cheia"),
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
