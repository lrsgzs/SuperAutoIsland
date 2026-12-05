namespace SuperAutoIsland.Attributes;

/// <summary>
///     标记该属性变化后需要重启应用才能生效。
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RestartRequiredAttribute : Attribute;
