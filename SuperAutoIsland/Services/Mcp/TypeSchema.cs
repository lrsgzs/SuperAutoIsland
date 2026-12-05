using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace SuperAutoIsland.Services.Mcp;

/// <summary>
///     把设置类型反射成 agent 可读的 JSON schema。
/// </summary>
/// <remarks>
///     相比 <c>ActionSerializer</c> 的调试输出，这里补上了：
///     递归深度与环保护、属性取值异常吞掉、集合/字典的元素类型、枚举取值清单，
///     以及颜色/时间等常见类型的编码提示。输出形状：
///     <code>
///     { "type": "QuitActionSettings", "properties": { "Prop": { "type": "String", "default": null } } }
///     </code>
/// </remarks>
public static class TypeSchema
{
    private const int MaxProperties = 300;

    private static readonly ConcurrentDictionary<Type, object?> DefaultCache = new();

    /// <summary>设置类型的反射结果缓存：同一类型只反射一次（类实例只读，取出时克隆给调用方）。</summary>
    private static readonly ConcurrentDictionary<(Type Type, int MaxDepth), JsonObject> DescribeCache = new();

    private static readonly JsonSerializerOptions ValueOptions = new()
    {
        WriteIndented = false
    };

    /// <summary>
    ///     描述一个类型。
    /// </summary>
    /// <param name="type">目标类型</param>
    /// <param name="maxDepth">最大递归深度</param>
    public static JsonObject Describe(Type type, int maxDepth = 4)
    {
        var depth = Math.Clamp(maxDepth, 1, 8);
        var cached = DescribeCache.GetOrAdd((type, depth), static key => DescribeCore(key.Type, key.MaxDepth, [], 0));
        return (JsonObject)cached.DeepClone();
    }

    /// <summary>
    ///     尝试创建默认实例（用于读取属性默认值）。失败时返回 null。
    /// </summary>
    public static object? TryCreateDefault(Type type)
    {
        return DefaultCache.GetOrAdd(type, static t =>
        {
            if (t.IsAbstract || t.IsInterface || t.IsArray) return null;
            try
            {
                return Activator.CreateInstance(t);
            }
            catch
            {
                return null;
            }
        });
    }

    private static JsonObject DescribeCore(Type type, int maxDepth, HashSet<Type> path, int depth)
    {
        var node = new JsonObject { ["type"] = FriendlyName(type) };

        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null)
        {
            node["nullable"] = true;
            foreach (var (key, value) in DescribeCore(underlying, maxDepth, path, depth))
            {
                node[key] = value?.DeepClone();
            }

            return node;
        }

        if (Hint(type) is { } hint) node["hint"] = hint;

        if (type.IsEnum)
        {
            var values = new JsonArray();
            foreach (var name in Enum.GetNames(type))
            {
                values.Add(new JsonObject
                {
                    ["name"] = name,
                    ["value"] = Convert.ToInt64(Enum.Parse(type, name))
                });
            }

            node["values"] = values;
            return node;
        }

        if (IsScalar(type)) return node;

        if (depth >= maxDepth)
        {
            node["truncated"] = true;
            return node;
        }

        if (!path.Add(type))
        {
            node["circular"] = true;
            return node;
        }

        try
        {
            if (TryGetDictionary(type, out var keyType, out var valueType))
            {
                node["keys"] = DescribeCore(keyType, maxDepth, path, depth + 1);
                node["values"] = DescribeCore(valueType, maxDepth, path, depth + 1);
            }
            else if (TryGetCollection(type, out var itemType))
            {
                node["items"] = DescribeCore(itemType, maxDepth, path, depth + 1);
            }
            else
            {
                node["properties"] = DescribeProperties(type, maxDepth, path, depth);
            }
        }
        finally
        {
            path.Remove(type);
        }

        return node;
    }

    private static JsonObject DescribeProperties(Type type, int maxDepth, HashSet<Type> path, int depth)
    {
        var properties = new JsonObject();
        var instance = TryCreateDefault(type);

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.Name))
        {
            if (!property.CanRead || property.GetMethod is not { IsPublic: true }) continue;
            if (property.GetIndexParameters().Length > 0) continue;
            if (property.GetCustomAttribute<JsonIgnoreAttribute>() is not null) continue;

            var propertyNode = DescribeCore(property.PropertyType, maxDepth, path, depth + 1);
            if (instance is not null)
            {
                try
                {
                    var enumType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                    var value = property.GetValue(instance);

                    if (enumType.IsEnum)
                    {
                        // 真实反序列化走的是默认 JsonSerializerOptions，只有标了 JsonStringEnumConverter
                        // 的枚举才认名字，其余的必须传数字。default 也跟着给成真正能用的形式。
                        var acceptsString = AcceptsStringEnum(property, enumType);
                        propertyNode["acceptsString"] = acceptsString;

                        if (value is null)
                        {
                            propertyNode["default"] = null;
                        }
                        else if (acceptsString)
                        {
                            propertyNode["default"] = JsonValue.Create(Enum.GetName(enumType, value)!);
                        }
                        else
                        {
                            propertyNode["default"] = JsonValue.Create(Convert.ToInt64(value));
                        }
                    }
                    else
                    {
                        propertyNode["default"] = JsonSerializer.SerializeToNode(value, ValueOptions);
                    }
                }
                catch
                {
                    propertyNode["defaultUnavailable"] = true;
                }
            }

            if (IsMvvmNoise(property))
            {
                // 典型例子是 ObservableRecipient.IsActive：CommunityToolkit.Mvvm 的 UI 状态字段，
                // 会跟着设置一起被序列化，但对自动化逻辑毫无意义，没必要让 agent 去琢磨它。
                propertyNode["ignored"] = true;
                propertyNode["note"] = "MVVM 框架（CommunityToolkit.Mvvm）自带的 UI 状态字段，是垃圾内容：不需要思考它的含义，也不要传它。";
            }

            properties[property.Name] = propertyNode;
            if (properties.Count >= MaxProperties) break;
        }

        return properties;
    }

    /// <summary>
    ///     该属性是不是从 MVVM 框架基类（CommunityToolkit.Mvvm）继承下来的 UI 状态字段。
    ///     设置类普遍继承 <c>ObservableRecipient</c>，于是 <c>IsActive</c> 这类属性会混进设置 schema。
    /// </summary>
    private static bool IsMvvmNoise(PropertyInfo property)
    {
        return property.DeclaringType?.Namespace is { } ns
               && ns.StartsWith("CommunityToolkit.Mvvm", StringComparison.Ordinal);
    }

    /// <summary>
    ///     该枚举属性是否接受字符串取值：属性上或枚举类型上标了 <see cref="JsonStringEnumConverter" />。
    /// </summary>
    private static bool AcceptsStringEnum(PropertyInfo property, Type enumType)
    {
        return HasStringEnumConverter(property.GetCustomAttribute<JsonConverterAttribute>())
               || HasStringEnumConverter(enumType.GetCustomAttribute<JsonConverterAttribute>());
    }

    private static bool HasStringEnumConverter(JsonConverterAttribute? attribute)
    {
        return attribute?.ConverterType is { } converterType
               && typeof(JsonStringEnumConverter).IsAssignableFrom(converterType);
    }

    private static bool TryGetDictionary(Type type, out Type keyType, out Type valueType)
    {
        keyType = valueType = typeof(object);
        var dictionary = type.GetInterfaces().Append(type).FirstOrDefault(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary<,>));
        if (dictionary is null) return false;

        var arguments = dictionary.GetGenericArguments();
        keyType = arguments[0];
        valueType = arguments[1];
        return true;
    }

    private static bool TryGetCollection(Type type, out Type itemType)
    {
        itemType = typeof(object);
        if (type.IsArray)
        {
            itemType = type.GetElementType()!;
            return true;
        }

        if (type == typeof(string)) return false;

        var enumerable = type.GetInterfaces().Append(type).FirstOrDefault(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        if (enumerable is null) return false;

        itemType = enumerable.GetGenericArguments()[0];
        return true;
    }

    private static bool IsScalar(Type type)
    {
        return type.IsPrimitive
               || type == typeof(string)
               || type == typeof(decimal)
               || type == typeof(Guid)
               || type == typeof(DateTime)
               || type == typeof(DateTimeOffset)
               || type == typeof(DateOnly)
               || type == typeof(TimeOnly)
               || type == typeof(TimeSpan)
               || type == typeof(Uri)
               || type == typeof(byte[]);
    }

    private static string? Hint(Type type)
    {
        if (type.FullName == "Avalonia.Media.Color")
            return "Avalonia 颜色：常用 #RRGGBB 或 #AARRGGBB 文本";
        if (type == typeof(TimeSpan)) return "TimeSpan 文本，如 00:05:00";
        if (type == typeof(DateTime)) return "ISO 8601 时间文本";
        if (type == typeof(DateOnly)) return "日期文本，如 2026-12-05";
        if (type == typeof(TimeOnly)) return "时间文本，如 08:00:00";
        if (type == typeof(Guid)) return "GUID 字符串";
        if (type == typeof(Uri)) return "URL 文本";
        if (type == typeof(byte[])) return "Base64 文本";
        return null;
    }

    private static string FriendlyName(Type type)
    {
        if (type.IsArray) return $"{FriendlyName(type.GetElementType()!)}[]";
        if (!type.IsGenericType) return type.Name;

        var name = type.Name[..type.Name.IndexOf('`')];
        var arguments = string.Join(", ", type.GetGenericArguments().Select(FriendlyName));
        return $"{name}<{arguments}>";
    }
}
