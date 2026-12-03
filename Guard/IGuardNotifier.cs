using System;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;

namespace NINA.Plugin.FlatPanelProtect.Guard;

/// <summary>
/// Every message the plugin writes goes through here, never straight to NINA's static Logger: the tests swap this for
/// a recording fake, so a test run never writes files into the real NINA log folder.
/// </summary>
public interface IGuardNotifier {
    /// <summary>Log the error and show it to the user.</summary>
    void Error(string message);
    /// <summary>Log only.</summary>
    void Info(string message);
    /// <summary>Log an exception only (the caller shows its own message).</summary>
    void LogError(string message, Exception ex);
}

public sealed class NinaGuardNotifier : IGuardNotifier {
    public void Error(string message) {
        Logger.Error(message);
        // NINA's ShowError keeps the error toast up for 24 h.
        Notification.ShowError(message);
    }

    public void Info(string message) => Logger.Info(message);

    public void LogError(string message, Exception ex) => Logger.Error(message, ex);
}
