using System.Reflection;

namespace GameFrameX.Advertisement.Abstract;

/// <summary>
/// 广告回调 Provider 绑定注册表。
/// </summary>
public static class AdvertisementCallbackProviderRegistry
{
    private const string AssemblyPrefix = "GameFrameX.Advertisement";

    private static readonly Lazy<IReadOnlyDictionary<string, ProviderBinding>> Map = new(Build, true);

    /// <summary>
    /// 按 Provider 查询绑定信息。未注册返回 false。
    /// </summary>
    public static bool TryGet(string provider, out ProviderBinding? binding)
    {
        var key = Normalize(provider);
        if (key.Length == 0)
        {
            binding = null;
            return false;
        }

        return Map.Value.TryGetValue(key, out binding);
    }

    /// <summary>
    /// 返回全部已注册 Provider 清单。
    /// </summary>
    public static List<AdvertisementCallbackProviderItem> GetProviders()
    {
        return Map.Value
            .Values
            .Select(binding => new AdvertisementCallbackProviderItem { Value = binding.Provider, Label = binding.Label })
            .OrderBy(item => item.Value, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 返回全部已注册 Provider 标识集合。
    /// </summary>
    public static IReadOnlyCollection<string> GetProviderNames()
    {
        return Map.Value.Values.Select(binding => binding.Provider).ToList();
    }

    /// <summary>
    /// 标准化广告 Provider。
    /// </summary>
    public static string Normalize(string provider)
    {
        return provider?.Trim() ?? string.Empty;
    }

    /// <summary>
    /// 先加载当前宿主声明依赖的广告程序集，再冻结绑定表，避免首次访问顺序遗漏尚未使用的 Provider。
    /// 仅加载程序集元数据中的显式依赖，不扫描目录或接收请求指定的程序集名称。
    /// </summary>
    private static IReadOnlyDictionary<string, ProviderBinding> Build()
    {
        var result = new Dictionary<string, ProviderBinding>(StringComparer.Ordinal);
        var candidates = new Dictionary<string, Assembly>(StringComparer.Ordinal);
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic)
            {
                continue;
            }

            var name = assembly.GetName();
            if (name.Name?.StartsWith(AssemblyPrefix, StringComparison.Ordinal) == true)
            {
                candidates.TryAdd(name.FullName, assembly);
            }

            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (reference.Name?.StartsWith(AssemblyPrefix, StringComparison.Ordinal) == true
                    && !candidates.ContainsKey(reference.FullName))
                {
                    candidates.Add(reference.FullName, Assembly.Load(reference));
                }
            }
        }

        foreach (var assembly in candidates.Values)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException)
            {
                continue;
            }

            CollectFromTypes(types, result);
        }

        return result;
    }

    private static void CollectFromTypes(Type[] types, Dictionary<string, ProviderBinding> result)
    {
        foreach (var type in types)
        {
            if (type.IsAbstract || type.IsInterface || !typeof(IAdvertisementCallbackOptionSetting).IsAssignableFrom(type))
            {
                continue;
            }

            var attr = type.GetCustomAttribute<AdvertisementCallbackProviderAttribute>();
            if (attr == null || string.IsNullOrWhiteSpace(attr.Name))
            {
                continue;
            }

            if (result.ContainsKey(attr.Name))
            {
                throw new InvalidOperationException(
                    $"广告回调 Provider 标识冲突：'{attr.Name}' 同时标注在 {type.FullName} 与 {result[attr.Name].OptionType.FullName}");
            }

            result[attr.Name] = new ProviderBinding(attr.Name, attr.Label, type);
        }
    }

    /// <summary>
    /// 单个 Provider 的绑定信息。
    /// </summary>
    public sealed class ProviderBinding
    {
        /// <summary>
        /// Provider 标识。
        /// </summary>
        public string Provider { get; }

        /// <summary>
        /// Provider 展示名称。
        /// </summary>
        public string Label { get; }

        /// <summary>
        /// Provider 对应的 Option 类型。
        /// </summary>
        public Type OptionType { get; }

        public ProviderBinding(string provider, string label, Type optionType)
        {
            Provider = provider;
            Label = string.IsNullOrWhiteSpace(label) ? provider : label;
            OptionType = optionType;
        }
    }
}