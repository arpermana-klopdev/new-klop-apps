using System.Reflection;
using KLOP.Platform.Application;

namespace KLOP.Platform.Infrastructure;

public class SqliteRepositoryProxy : DispatchProxy
{
    private static readonly MethodInfo FaultedTaskMethod =
        typeof(SqliteRepositoryProxy).GetMethod(nameof(FaultedTask), BindingFlags.Static | BindingFlags.NonPublic)!;

    private object target = null!;

    public static T Create<T>(object target) where T : class
    {
        var proxy = DispatchProxy.Create<T, SqliteRepositoryProxy>();
        ((SqliteRepositoryProxy)(object)proxy).target = target;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod is null)
            return Task.FromException(new PlatformFeatureUnavailableException());

        var implementation = target.GetType().GetMethod(
            targetMethod.Name,
            BindingFlags.Instance | BindingFlags.Public,
            binder: null,
            targetMethod.GetParameters().Select(parameter => parameter.ParameterType).ToArray(),
            modifiers: null);
        if (implementation is not null)
        {
            try
            {
                return implementation.Invoke(target, args);
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                return FailedTask(targetMethod.ReturnType, exception.InnerException);
            }
        }

        return FailedTask(targetMethod.ReturnType, new PlatformFeatureUnavailableException());
    }

    private static object FailedTask(Type returnType, Exception exception)
    {
        if (returnType == typeof(Task))
            return Task.FromException(exception);
        if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
            return FaultedTaskMethod.MakeGenericMethod(returnType.GenericTypeArguments[0])
                .Invoke(null, [exception])!;
        throw new PlatformFeatureUnavailableException();
    }

    private static Task<T> FaultedTask<T>(Exception exception) => Task.FromException<T>(exception);
}
