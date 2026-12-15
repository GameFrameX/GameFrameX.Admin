using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

/// <summary>只读检查原版程序集里可定位的业务复核调用，供逐键复核来源。命中调用指令本身不授予权限，也不证明所有控制流都经过该调用。</summary>
internal static class OriginalGuardReferences
{
    private static readonly Dictionary<short, OpCode> Opcodes = typeof(OpCodes).GetFields()
        .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => o.Value);

    internal static string Collect(MethodInfo method, Type service)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var queue = new Queue<MethodInfo>();
        var seen = new HashSet<MethodInfo>();
        queue.Enqueue(method);
        while (queue.TryDequeue(out var next))
        {
            if (!seen.Add(next)) continue;
            foreach (var target in Calls(next))
            {
                var type = target.DeclaringType!;
                if (type == typeof(GameFrameX.Core.Service.Application.IApplicationMutationAuthorizer)
                    || type == typeof(GameFrameX.Core.Service.Application.ApplicationReadGuard)
                    || type == typeof(GameFrameX.Core.Service.Application.ApplicationMutationGuard)
                    || type == typeof(GameFrameX.Core.Service.Application.MixedScopeReadGuard)
                    || type == typeof(GameFrameX.Core.Service.Application.ApplicationAuthorizationService))
                {
                    found.Add(type.FullName + "::" + target.Name);
                }
                else if (type == typeof(GameFrameX.Application.GmCenter.LiveOps.Dispatch.IOnlineLiveOpsDispatchService))
                {
                    var implementation = typeof(GameFrameX.Application.GmCenter.LiveOps.Dispatch.OnlineLiveOpsDispatchService);
                    var map = implementation.GetInterfaceMap(type);
                    var slot = Array.IndexOf(map.InterfaceMethods, target);
                    if (slot >= 0) found.Add(map.InterfaceMethods[slot].DeclaringType!.FullName + "::" + target.Name);
                }
                else if (BelongsToService(type, service)
                         || target.IsStatic && type.Assembly == service.Assembly && type.Namespace == "GameFrameX.Application.GmCenter"
                            && target.ReturnType == typeof(Task<long>))
                {
                    queue.Enqueue(target);
                }
            }
        }
        return string.Join("|", found);
    }

    private static bool BelongsToService(Type type, Type service)
    {
        while (type.IsNested && type.IsDefined(typeof(CompilerGeneratedAttribute), false))
            type = type.DeclaringType!;
        for (var parent = service; parent != null && parent != typeof(object); parent = parent.BaseType)
            if (type == parent || type.IsGenericType && parent.IsGenericType && type.GetGenericTypeDefinition() == parent.GetGenericTypeDefinition())
                return true;
        return false;
    }

    private static IEnumerable<MethodInfo> Calls(MethodInfo method)
    {
        var machine = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
        var body = machine?.GetMethod("MoveNext", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance) ?? method;
        var il = body.GetMethodBody()?.GetILAsByteArray() ?? Array.Empty<byte>();
        for (int p = 0; p < il.Length;)
        {
            short value = il[p++];
            if (value == 0xfe) value = unchecked((short)(0xfe00 | il[p++]));
            var op = Opcodes[value];
            if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Ldftn || op == OpCodes.Ldvirtftn)
            {
                if (body.Module.ResolveMethod(BitConverter.ToInt32(il, p), body.DeclaringType?.GetGenericArguments(), body.GetGenericArguments()) is MethodInfo target)
                    yield return target;
            }

            p += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, p),
                _ => 4
            };
        }
    }
}
