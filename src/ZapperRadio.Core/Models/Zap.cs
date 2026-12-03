namespace ZapperRadio.Core.Models;

/// <summary>Why the station being listened to changed.</summary>
public enum ZapKind
{
    /// <summary>The zapper left an ad break.</summary>
    AdBreak,

    /// <summary>The zapper left someone talking.</summary>
    Speech,

    /// <summary>The zapper went back to the station it left, or to the home station, once its break was over.</summary>
    Back,

    /// <summary>You picked the station yourself.</summary>
    Picked,
}

/// <summary>A change of the station being listened to, from one station to another.</summary>
public sealed record Zap(ZapKind Kind, string FromName, string FromUrl, string ToName, string ToUrl, DateTimeOffset At);
