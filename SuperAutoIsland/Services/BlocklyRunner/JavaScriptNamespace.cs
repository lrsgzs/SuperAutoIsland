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
    /// <returns>Promise</returns>
    public async Task<object?> CallAction(string id, object data)
    {
        _logger.BaseLog("TRACE", "收到 CallAction");
        await _callAction(id, data);
        // 返回 null，让 Jint 把 Promise 解析成 undefined；否则非泛型 Task 会被解析成内部的 VoidTaskResult 结构体
        return null;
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