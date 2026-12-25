using System.Text.Json;
using System.Text.Json.Serialization;

namespace RebootManager.IPC;

/// <summary>Closed set of commands. The service never accepts paths, executables, scripts or free-form commands.</summary>
public enum IpcCommand
{
    GetStatus,
    WaitForUpdate,
    Snooze,
    RestartNow,
    ScheduleRestart,
    CancelSchedule,
    ReportNotification,
    ReportSignals,
    Log,
    Reevaluate,
}

public sealed record ClientSignals
{
    public bool PresentationMode { get; init; }
    public bool FullScreen { get; init; }
    public bool MeetingLikely { get; init; }
}

public sealed record IpcRequest
{
    public int Version { get; init; } = IpcProtocol.Version;
    public Guid RequestId { get; init; } = Guid.NewGuid();
    public IpcCommand Command { get; init; }
    public long? LastSeq { get; init; }
    public int? SnoozeMinutes { get; init; }
    public DateTime? ScheduleUtc { get; init; }
    public string? Report { get; init; }
    public string? Channel { get; init; }
    public ClientSignals? Signals { get; init; }
    public string? LogLevel { get; init; }
    public string? LogMessage { get; init; }
}

public sealed record IpcResponse
{
    /// <summary>Code of an authorized restart that Windows did not accept; the message holds the reason given by Windows.</summary>
    public const string RestartRefused = "RestartRefused";

    public int Version { get; init; } = IpcProtocol.Version;
    public Guid RequestId { get; init; }
    public bool Ok { get; init; }
    public string Code { get; init; } = "";
    public string Message { get; init; } = "";
    public StatusDto? Status { get; init; }

    public static IpcResponse Fail(Guid id, string code, string message) => new() { RequestId = id, Ok = false, Code = code, Message = message };
}

/// <summary>Everything a user agent needs to render notifications. Texts are raw policy texts; the agent renders variables as plain text.</summary>
public sealed record StatusDto
{
    /// <summary>Version of the running service. Empty when a service of version 1.0 answers.</summary>
    public string ServiceVersion { get; init; } = "";

    /// <summary>When the service evaluated the device for the last time. Missing until the first evaluation, and from version 1.0.</summary>
    public DateTime? LastEvaluationUtc { get; init; }

    public string State { get; init; } = "";
    public string Mode { get; init; } = "";
    public string Stage { get; init; } = "";

    /// <summary>Compliant, WarningPeriod or Overdue: the uptime against the warning threshold and the maximum of the policy.</summary>
    public string Compliance { get; init; } = "";

    public bool PolicyValid { get; init; }
    public Guid CycleId { get; init; }
    public long NotificationSeq { get; init; }

    /// <summary>Increases on every status change; WaitForUpdate returns when it is greater than LastSeq.</summary>
    public long StatusVersion { get; init; }

    public bool NotifyThisSession { get; init; }
    public bool AgentShouldExit { get; init; }
    public DateTime NowUtc { get; init; }
    public long UptimeMs { get; init; }
    public DateTime LastBootUtc { get; init; }
    public DateTime? DeadlineUtc { get; init; }
    public DateTime? CountdownEndsUtc { get; init; }
    public DateTime? SnoozeUntilUtc { get; init; }
    public DateTime? ScheduledRestartUtc { get; init; }
    public int SnoozesUsed { get; init; }
    public int? SnoozesRemaining { get; init; }
    public int? NextSnoozeMinutes { get; init; }
    public IReadOnlyList<int> SnoozeOptionsMinutes { get; init; } = [];
    public bool CanSnooze { get; init; }
    public bool CanSchedule { get; init; }
    public bool CanCancelSchedule { get; init; }
    public bool CanRestartNow { get; init; }

    /// <summary>Somebody else is signed in to this computer too: a restart ends their session as well.</summary>
    public bool OtherUsersSignedIn { get; init; }

    public bool PendingUpdateRestart { get; init; }
    public string? DeferralReason { get; init; }
    public double ProgressPercent { get; init; }
    public UiPolicyDto Ui { get; init; } = new();
}

/// <summary>Subset of the policy used by the UI (branding, texts and behavior), with branding images already validated by the service.</summary>
public sealed record UiPolicyDto
{
    public string Language { get; init; } = "Auto";
    public string CompanyName { get; init; } = "";
    public string DepartmentName { get; init; } = "";
    public string ApplicationDisplayName { get; init; } = "Reboot Manager";
    public string? LogoFile { get; init; }
    public string? BannerFile { get; init; }
    public string? IconFile { get; init; }
    public string PrimaryColor { get; init; } = "#0F6CBD";
    public string SecondaryColor { get; init; } = "#0A3D73";
    public string WarningColor { get; init; } = "#F7B500";
    public string CriticalColor { get; init; } = "#C42B1C";
    public string ThemeMode { get; init; } = "System";
    public string SupportUrl { get; init; } = "";
    public string SupportEmail { get; init; } = "";
    public string SupportPhone { get; init; } = "";
    public string NotificationTitle { get; init; } = "";
    public string WindowTitle { get; init; } = "";
    public string InitialMessage { get; init; } = "";
    public string WarningMessage { get; init; } = "";
    public string CriticalMessage { get; init; } = "";
    public string FinalCountdownMessage { get; init; } = "";
    public string FooterMessage { get; init; } = "";
    public string RestartNowButtonText { get; init; } = "";
    public string SnoozeButtonText { get; init; } = "";
    public string ScheduleButtonText { get; init; } = "";
    public string SupportButtonText { get; init; } = "";
    public string NotificationMode { get; init; } = "ToastWithDialogFallback";
    public bool ToastEnabled { get; init; } = true;
    public bool DialogEnabled { get; init; } = true;
    public string ToastFallback { get; init; } = "OnFailureOrDisabled";
    public string DialogPosition { get; init; } = "Center";
    public string NotificationSound { get; init; } = "Default";
    public string NotificationPriority { get; init; } = "High";
    public string WindowCloseBehavior { get; init; } = "CloseAndRemind";
    public string FinalCountdownVisibility { get; init; } = "AllowMinimize";
    public bool ShowCompanyName { get; init; } = true;
    public bool ShowUptime { get; init; } = true;
    public bool ShowDeadline { get; init; } = true;
    public bool ShowRemainingSnoozes { get; init; } = true;
    public bool ShowSupportLink { get; init; } = true;
    public bool ShowProgressBar { get; init; } = true;
    public bool ConfirmRestartNow { get; init; } = true;
    public int IgnoredNotificationTimeoutMinutes { get; init; } = 10;
    public bool PreventDuplicateNotifications { get; init; } = true;
    public bool DeferDuringPresentation { get; init; } = true;
    public bool DeferDuringFullScreen { get; init; }
    public bool DeferDuringMeetings { get; init; } = true;
    public bool UiAutoRestore { get; init; } = true;
    public bool DiagnosticMode { get; init; }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IpcRequest))]
[JsonSerializable(typeof(IpcResponse))]
internal sealed partial class IpcJsonContext : JsonSerializerContext;

public static class IpcJson
{
    public static byte[] Serialize(IpcRequest r) => JsonSerializer.SerializeToUtf8Bytes(r, IpcJsonContext.Default.IpcRequest);
    public static byte[] Serialize(IpcResponse r) => JsonSerializer.SerializeToUtf8Bytes(r, IpcJsonContext.Default.IpcResponse);
    public static IpcRequest? DeserializeRequest(ReadOnlySpan<byte> b) => JsonSerializer.Deserialize(b, IpcJsonContext.Default.IpcRequest);
    public static IpcResponse? DeserializeResponse(ReadOnlySpan<byte> b) => JsonSerializer.Deserialize(b, IpcJsonContext.Default.IpcResponse);
}
