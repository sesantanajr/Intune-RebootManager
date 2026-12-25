namespace RebootManager.Core.Policy;

/// <summary>Cross-field (semantic) validation. Type and range are validated by PolicyLoader against the catalog.</summary>
public static class PolicyValidator
{
    public static IReadOnlyList<PolicyIssue> Validate(PolicySettings s)
    {
        var e = new List<PolicyIssue>();
        void Err(string v, string m) => e.Add(new PolicyIssue(PolicyIssueSeverity.Error, v, m));
        void Warn(string v, string m) => e.Add(new PolicyIssue(PolicyIssueSeverity.Warning, v, m));

        if (s.WarningThresholdHours >= s.MaximumUptimeHours)
        {
            Err(nameof(s.WarningThresholdHours), $"Warning threshold ({s.WarningThresholdHours} h) must be lower than the maximum uptime ({s.MaximumUptimeHours} h).");
        }

        if (s.FinalCountdownMs >= s.MaximumUptimeMs - s.WarningThresholdMs && s.WarningThresholdHours < s.MaximumUptimeHours)
        {
            Warn(nameof(s.FinalCountdownMinutes), "The final countdown is longer than the warning period; users will see the countdown right after the first reminder.");
        }

        var snoozeNeedsSequence = s.SnoozeEnabled && s.SnoozeStrategy is SnoozeStrategy.Progressive or SnoozeStrategy.Fixed or SnoozeStrategy.DeadlineOnly;
        var seq = PolicySettings.ParseIntList(s.SnoozeSequence, 1, 10080);
        if (seq is null)
        {
            if (snoozeNeedsSequence)
            {
                Err(nameof(s.SnoozeSequence), "Snooze sequence must be a comma-separated list of 1 to 20 whole numbers between 1 and 10080 minutes.");
            }
            else if (!string.IsNullOrWhiteSpace(s.SnoozeSequence))
            {
                Warn(nameof(s.SnoozeSequence), "Snooze sequence is invalid but not used by the current strategy.");
            }
        }
        else if (snoozeNeedsSequence)
        {
            if (s.SnoozeStrategy == SnoozeStrategy.Progressive)
            {
                for (var i = 1; i < seq.Count; i++)
                {
                    if (seq[i] >= seq[i - 1])
                    {
                        Err(nameof(s.SnoozeSequence), "Progressive strategy requires a strictly decreasing sequence.");
                        break;
                    }
                }

                if (s.MaximumSnoozes > seq.Count)
                {
                    Warn(nameof(s.MaximumSnoozes), $"Maximum snoozes ({s.MaximumSnoozes}) is larger than the sequence ({seq.Count}); the last value ({seq[^1]} min) is reused.");
                }
                else if (s.MaximumSnoozes < seq.Count)
                {
                    Warn(nameof(s.MaximumSnoozes), $"Only the first {s.MaximumSnoozes} values of the sequence are used.");
                }
            }

            if (seq.Max() < s.MinimumSnoozeMinutes)
            {
                Warn(nameof(s.MinimumSnoozeMinutes), "Every snooze is shorter than the minimum snooze duration; no snooze will be offered.");
            }

            if ((long)seq[0] * PolicySettings.MinuteMs > s.MaximumUptimeMs - s.WarningThresholdMs)
            {
                Warn(nameof(s.SnoozeSequence), "The first snooze is longer than the warning period; it will be shortened to the deadline.");
            }
        }

        if (s.SnoozeEnabled && s.SnoozeStrategy is SnoozeStrategy.Progressive or SnoozeStrategy.Fixed && s.MaximumSnoozes == 0)
        {
            Warn(nameof(s.MaximumSnoozes), "Maximum snoozes is 0: no snooze is offered.");
        }

        if (s.MaintenanceWindowEnabled)
        {
            if (PolicySettings.ParseDays(s.AllowedDays) is null)
            {
                Err(nameof(s.AllowedDays), "Allowed days must use Mon,Tue,Wed,Thu,Fri,Sat,Sun.");
            }

            var start = s.MaintenanceStart;
            var end = s.MaintenanceEnd;
            if (start is null)
            {
                Err(nameof(s.MaintenanceStartTime), "Start time must use HH:mm (24 h).");
            }

            if (end is null)
            {
                Err(nameof(s.MaintenanceEndTime), "End time must use HH:mm (24 h).");
            }

            if (start is not null && end is not null)
            {
                var len = end.Value > start.Value ? end.Value - start.Value : TimeSpan.FromDays(1) - start.Value + end.Value;
                if (start == end)
                {
                    Err(nameof(s.MaintenanceEndTime), "The maintenance window has no duration.");
                }
                else if (len.TotalMinutes < s.FinalCountdownMinutes + 15)
                {
                    Warn(nameof(s.MaintenanceEndTime), "The maintenance window is shorter than the final countdown plus 15 minutes.");
                }
            }
        }

        if (s.ActiveHoursConfigured && s.ActiveHoursStart == s.ActiveHoursEnd)
        {
            Err(nameof(s.ActiveHoursEnd), "Active hours start and end must differ.");
        }

        foreach (var (name, value) in new[] { (nameof(s.PrimaryColor), s.PrimaryColor), (nameof(s.SecondaryColor), s.SecondaryColor), (nameof(s.WarningColor), s.WarningColor), (nameof(s.CriticalColor), s.CriticalColor) })
        {
            if (!PolicySettings.ColorPattern.IsMatch(value))
            {
                Warn(name, "Color must use #RRGGBB; the built-in color is used.");
            }
        }

        if (s.DeadlinePrecedence == DeadlinePrecedence.DeadlineWins && (s.MaintenanceWindowEnabled || s.ActiveHoursConfigured))
        {
            Warn(nameof(s.DeadlinePrecedence), "The deadline wins: at the maximum uptime the device restarts even outside the maintenance window or inside active hours. Set Configure Deadline Precedence to windows and exceptions first to wait for them.");
        }

        if (!s.RemindersHaveAChannel)
        {
            Warn(nameof(s.NotificationMode), "Toasts and the dialog are both unavailable with these values: reminders appear only as an icon in the notification area. The final countdown still opens the dialog.");
        }

        if (s.SupportUrl.Length > 0 && s.ShownSupportUrl.Length == 0)
        {
            Warn(nameof(s.SupportUrl), "Support URL must be an https:// address without credentials; the link is hidden.");
        }

        if (s.SupportEmail.Length > 0 && s.ShownSupportEmail.Length == 0)
        {
            Warn(nameof(s.SupportEmail), "Support e-mail is not valid; it is hidden.");
        }

        if (s.SupportPhone.Length > 0 && s.ShownSupportPhone.Length == 0)
        {
            Warn(nameof(s.SupportPhone), "Support phone accepts digits, spaces and + ( ) - . only; it is hidden.");
        }

        foreach (var (name, value) in new[] { (nameof(s.LogoSha256), s.LogoSha256), (nameof(s.BannerSha256), s.BannerSha256), (nameof(s.IconSha256), s.IconSha256) })
        {
            if (value.Length > 0 && !PolicySettings.Sha256Pattern.IsMatch(value))
            {
                Warn(name, "SHA-256 must have 64 hexadecimal characters; the image is rejected.");
            }
        }

        foreach (var (name, value) in new[] { (nameof(s.LogoPath), s.LogoPath), (nameof(s.BannerPath), s.BannerPath), (nameof(s.NotificationIconPath), s.NotificationIconPath) })
        {
            if (value.Length > 0 && Branding.ResourceLocation.Parse(value) is { IsValid: false } loc)
            {
                Warn(name, loc.Error ?? "Invalid image location; the built-in image is used.");
            }
        }

        if (PolicySettings.ParseNames(s.CriticalProcesses, PolicySettings.ProcessNamePattern, true) is null)
        {
            Err(nameof(s.CriticalProcesses), "Process list accepts names only (letters, digits, . _ - and spaces), comma-separated.");
        }

        if (PolicySettings.ParseNames(s.AllowedBrandingHosts, PolicySettings.HostPattern, false) is null)
        {
            Err(nameof(s.AllowedBrandingHosts), "Allowed hosts must be host names, comma-separated.");
        }

        if (s.AllowRemoteBranding && s.AllowedBrandingHostNames.Count == 0)
        {
            Warn(nameof(s.AllowRemoteBranding), "Remote branding is allowed but no host is listed; remote images are rejected.");
        }

        if (s.ManagementMode == ManagementMode.Enforce && !s.MandatoryRestart && !s.AuditMode)
        {
            Warn(nameof(s.MandatoryRestart), "Management mode is Enforce but Enable Mandatory Restart is not enabled: the device is only notified.");
        }

        if (s.RestartBehavior == RestartBehavior.ForceAppsAfterCountdown && s.FinalCountdownMinutes < 10)
        {
            Warn(nameof(s.FinalCountdownMinutes), "Force Apps After Countdown with a countdown shorter than 10 minutes gives users little time to save their work.");
        }

        if (s.CriticalStageHours > s.WarningStageHours)
        {
            Warn(nameof(s.CriticalStageHours), "Critical stage threshold is larger than the warning stage threshold.");
        }

        foreach (var (name, value) in new[]
                 {
                     (nameof(s.NotificationTitle), s.NotificationTitle), (nameof(s.WindowTitle), s.WindowTitle), (nameof(s.InitialMessage), s.InitialMessage),
                     (nameof(s.WarningMessage), s.WarningMessage), (nameof(s.CriticalMessage), s.CriticalMessage), (nameof(s.FinalCountdownMessage), s.FinalCountdownMessage),
                     (nameof(s.FooterMessage), s.FooterMessage),
                 })
        {
            foreach (var bad in Templating.MessageTemplate.UnknownVariables(value))
            {
                Warn(name, $"Unknown variable {{{bad}}} is shown as typed.");
            }
        }

        return e;
    }
}
