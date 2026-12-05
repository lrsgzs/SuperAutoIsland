using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using SuperAutoIsland.Attributes;

namespace SuperAutoIsland.Abstractions;

/// <summary>
///     属性变化后按需触发重启提示的可观察对象基类。
///     <para>
///         在属性上标注 <see cref="RestartRequiredAttribute" />，该属性变化后就会触发
///         <see cref="RestartPropertyChanged" />。属性名只在类型第一次发生变化时反射扫描一次并缓存，
///         后续变化只做一次哈希查找。
///     </para>
/// </summary>
public abstract class RestartAwareObservableObject : ObservableObject
{
    private static readonly ConcurrentDictionary<Type, HashSet<string>> RestartPropertiesByType = new();

    /// <summary>
    ///     需要重启的类型修改时触发的事件。参数为发生变化的属性名。
    ///     <para>
    ///         设置项分散在多个设置页面，因此带上属性名，便于各页面只响应自己展示的设置项，
    ///         避免同一个开关触发多次重启提示。
    ///     </para>
    /// </summary>
    public event Action<string>? RestartPropertyChanged;

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        // 与原先手写 setter 的顺序保持一致：先请求重启，再让配置处理器保存配置。
        if (e.PropertyName is { } propertyName && GetRestartProperties(GetType()).Contains(propertyName))
        {
            RestartPropertyChanged?.Invoke(propertyName);
        }

        base.OnPropertyChanged(e);
    }

    /// <summary>
    ///     获取某个类型上所有标注了 <see cref="RestartRequiredAttribute" /> 的属性名。
    /// </summary>
    private static HashSet<string> GetRestartProperties(Type type)
    {
        return RestartPropertiesByType.GetOrAdd(type, static targetType =>
        {
            var propertyNames = new HashSet<string>(StringComparer.Ordinal);

            foreach (var property in targetType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.IsDefined(typeof(RestartRequiredAttribute), inherit: true))
                {
                    propertyNames.Add(property.Name);
                }
            }

            return propertyNames;
        });
    }
}
