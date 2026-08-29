using System.Reflection;
using System.Runtime.ExceptionServices;

namespace KompasStampEditor.Services;

internal static class ComDispatch
{
    private const BindingFlags CommonFlags =
        BindingFlags.Public |
        BindingFlags.Instance |
        BindingFlags.IgnoreCase |
        BindingFlags.OptionalParamBinding;

    public static object? InvokeMethod(object target, string name, params object?[] arguments) =>
        Invoke(target, name, BindingFlags.InvokeMethod, arguments);

    public static object? InvokeMethodWithByRef(
        object target,
        string name,
        object?[] arguments,
        params int[] byRefIndexes)
    {
        var modifier = new ParameterModifier(arguments.Length);
        foreach (var index in byRefIndexes)
        {
            if (index >= 0 && index < arguments.Length)
            {
                modifier[index] = true;
            }
        }

        try
        {
            return target.GetType().InvokeMember(
                name,
                CommonFlags | BindingFlags.InvokeMethod,
                binder: null,
                target,
                arguments,
                modifiers: [modifier],
                culture: null,
                namedParameters: null);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    public static object? GetProperty(object target, string name) =>
        Invoke(target, name, BindingFlags.GetProperty, []);

    public static void SetProperty(object target, string name, object? value) =>
        Invoke(target, name, BindingFlags.SetProperty, [value]);

    private static object? Invoke(object target, string name, BindingFlags operation, object?[] arguments)
    {
        try
        {
            return target.GetType().InvokeMember(
                name,
                CommonFlags | operation,
                binder: null,
                target,
                arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }
}
