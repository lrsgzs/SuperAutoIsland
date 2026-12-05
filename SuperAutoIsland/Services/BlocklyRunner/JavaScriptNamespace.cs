using System.Diagnostics;
using System.Text.Json;
using ClassIsland.Shared;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.BlocklyRunner;

/// <summary>
///     js 运行时命名空间
/// </summary>
public class JavaScriptNamespace
{
    private readonly Logger<JavaScriptNamespace> _logger = new();

    /// <summary>
    ///     内部的 CallAction 实现
    /// </summary>
    private async Task _callAction(string id, object data)
    {
        var dataJson = JsonSerializer.Serialize(data);
        var jsonDocument = JsonDocument.Parse(dataJson);
        _logger.BaseLog("TRACE", $"Calling Action: {id} {dataJson}");

        var runnerService = IAppHost.GetService<SaiBlockRunner>();
        await runnerService.RunAction(id, jsonDocument.RootElement);
    }

    /// <summary>
    ///     内部的 GetRuleState 实现
    /// </summary>
    private async Task<bool> _getRuleState(string id, object data)
    {
        var dataJson = JsonSerializer.Serialize(data);
        var jsonDocument = JsonDocument.Parse(dataJson);
        _logger.BaseLog("TRACE", $"Getting Rule State: {id} {dataJson}");

        var runnerService = IAppHost.GetService<SaiBlockRunner>();
        var result = await runnerService.RunRule(id, jsonDocument.RootElement);
        return result;
    }

    /// <summary>
    ///     内部的 GetData 实现
    /// </summary>
    private async Task<object> _getData(string id, object data)
    {
        var dataJson = JsonSerializer.Serialize(data);
        var jsonDocument = JsonDocument.Parse(dataJson);
        _logger.BaseLog("TRACE", $"Getting Data: {id} {dataJson}");

        var runnerService = IAppHost.GetService<SaiBlockRunner>();
        return await runnerService.RunData(id, jsonDocument.RootElement);
    }

    /// <summary>
    ///     运行行动
    /// </summary>
    /// <param name="id">行动 id</param>
    /// <param name="data">行动 settings</param>
    /// <returns>Promise&lt;object&gt;，完成后给出 <c>{ ok, id, elapsedMs }</c>；行动本身失败时 Promise 被拒绝</returns>
    public async Task<object?> CallAction(string id, object data)
    {
        _logger.BaseLog("TRACE", "收到 CallAction");
        var stopwatch = Stopwatch.StartNew();
        await _callAction(id, data);
        // 返回一个普通对象（不是 null）：脚本能确认行动已跑完。用匿名类型是因为 Jint 会把公开属性映射成 JS 属性，
        // 而非泛型 Task 直接 return 会被解析成内部的 VoidTaskResult 结构体（见 GetData 的同类问题）。
        return new { ok = true, id, elapsedMs = stopwatch.ElapsedMilliseconds };
    }

    /// <summary>
    ///     获取规则状态
    /// </summary>
    /// <param name="id">规则 id</param>
    /// <param name="data">规则 settings</param>
    /// <returns>Promise&lt;bool&gt;</returns>
    public Task<bool> GetRuleState(string id, object data)
    {
        _logger.BaseLog("TRACE", "收到 GetRuleState");
        return _getRuleState(id, data);
    }

    /// <summary>
    ///     获取规则状态
    /// </summary>
    /// <param name="id">规则 id</param>
    /// <param name="data">规则 settings</param>
    /// <returns>Promise&lt;object&gt;</returns>
    public Task<object> GetData(string id, object data)
    {
        _logger.BaseLog("TRACE", "收到 GetData");
        return _getData(id, data);
    }
}