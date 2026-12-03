using System;
using System.Collections.Generic;
using NINA.Plugin.FlatPanelProtect.Guard;

namespace NINA.Plugin.FlatPanelProtect.Tests.Fakes;

public sealed class RecordingNotifier : IGuardNotifier {
    public List<string> Errors { get; } = new();
    public List<string> Infos { get; } = new();
    public List<(string Message, Exception Exception)> LoggedErrors { get; } = new();

    public void Error(string message) => Errors.Add(message);
    public void Info(string message) => Infos.Add(message);
    public void LogError(string message, Exception ex) => LoggedErrors.Add((message, ex));
}
