using System;
using System.Reflection;

namespace NINA.Plugin.FlatPanelProtect.Nina;

internal static class DeviceSwapper {
    /// <summary>
    /// Replaces the device property on a NINA view model (its setter is private) with a wrapper.
    /// No-op success when the current value is already wrapped.
    /// </summary>
    public static bool TrySwap<T>(object viewModel, string propertyName, Func<T, T> wrap, Func<T, bool> isWrapped, out string? error) where T : class {
        try {
            var property = viewModel.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property == null) {
                error = $"property '{propertyName}' not found on {viewModel.GetType().FullName}";
                return false;
            }
            var setter = property.GetSetMethod(nonPublic: true);
            if (setter == null) {
                error = $"property '{propertyName}' on {viewModel.GetType().FullName} has no setter";
                return false;
            }
            if (property.GetValue(viewModel) is not T current) {
                error = "no device";
                return false;
            }
            if (isWrapped(current)) {
                error = null;
                return true;
            }
            setter.Invoke(viewModel, new object[] { wrap(current) });
            error = null;
            return true;
        } catch (Exception ex) {
            error = ex is TargetInvocationException { InnerException: { } inner } ? inner.Message : ex.Message;
            return false;
        }
    }

    /// <summary>Returns the view model a NINA DeviceMediator holds in its protected "handler" field.</summary>
    public static object? FindRegisteredHandler(object mediator) {
        for (var type = mediator.GetType(); type != null; type = type.BaseType) {
            var field = type.GetField("handler", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (field != null) return field.GetValue(mediator);
        }
        return null;
    }
}
