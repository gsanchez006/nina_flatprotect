using NINA.Core.Utility;
using NINA.Core.Utility.Notification;

namespace NINA.Plugin.FlatPanelProtect.Guard;

public interface IGuardNotifier {
    void Error(string message);
    void Info(string message);
}

public sealed class NinaGuardNotifier : IGuardNotifier {
    public void Error(string message) {
        Logger.Error(message);
        // NINA's ShowError keeps the error toast up for 24 h.
        Notification.ShowError(message);
    }

    public void Info(string message) => Logger.Info(message);
}
