using Acornima.Ast;
using Jint;
using Jint.Native;
using Jint.WebApi;
using SuperAutoIsland.Enums;
using SuperAutoIsland.Models;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.BlocklyRunner;

/// <summary>
///     Blockly 项目运行器
/// </summary>
/// <remarks>
///     运行策略：
///     <list type="bullet">
///         <item>
///             每次运行新建一个 <see cref="Engine" />。Jint 的引擎不是线程安全的（官方原话：one engine, one
///             thread），而运行会被「编辑器点运行」「自动化触发」「设置页运行」并发发起，所以不做引擎复用。
///         </item>
///         <item>脚本一律丢到线程池执行，不在调用线程（可能是 UI 线程）上跑。</item>
///     </list>
/// </remarks>
public class BlocklyRunner
{
    /// <summary>
    ///     单次运行的语句预算，用来兜住 <c>while (true) { }</c> 之类的死循环。
    /// </summary>
    public const int DefaultMaxStatements = 10_000_000;

    /// <summary>
    ///     网络请求单个响应体的字节上限（8 MiB），防止脚本一个请求把内存吃满。
    /// </summary>
    public const long FetchMaxResponseBytes = 8L * 1024 * 1024;

    /// <summary>
    ///     网络请求的默认 UserAgent（桌面 Edge 的 UA）。
    /// </summary>
    public const string FetchDefaultUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/156.0.0.0 Safari/537.36 Edg/156.0.0.0";

    /// <summary>
    ///     单次运行的最大递归深度。
    /// </summary>
    public const int DefaultMaxRecursionDepth = 256;

    /// <summary>
    ///     脚本可用的 Web API：<see cref="WebApiFeatures" /> 里除 IndexedDB 外的全部功能。
    /// </summary>
    private static readonly WebApiFeatures EnabledWebApiFeatures =
        Enum.GetValues<WebApiFeatures>().Aggregate(WebApiFeatures.None, (all, feature) => all | feature)
        & ~WebApiFeatures.IndexedDb;

    private readonly Logger<BlocklyRunner> _logger = new();

    /// <summary>
    ///     运行 js 脚本
    /// </summary>
    /// <param name="script">脚本代码</param>
    /// <param name="cancellationToken">中断 token</param>
    /// <param name="logSink">日志回流口</param>
    /// <returns>脚本的完成值（<c>return</c> 的值或最后一个表达式的值），没有值时是 null</returns>
    public async Task<object?> RunJavaScript(string script, CancellationToken cancellationToken = default,
                                             Action<string, string>? logSink = null)
    {
        _logger.Log("开始运行 JavaScript 脚本");
        _logger.Debug(script);

        object? returnValue = null;

        await Task.Run(async () =>
        {
            // localStorage 落在主配置里，一次运行结束时统一落盘（见 ScriptLocalStorageProvider）
            var localStorage = new ScriptLocalStorageProvider(
                GlobalConstants.Configs.MainConfig!.Data.ScriptLocalStorage,
                () => GlobalConstants.Configs.MainConfig!.Data.NotifyScriptLocalStorageChanged());

            using var engine = CreateEngine(cancellationToken, logSink, localStorage);
            try
            {
                // 先按原文（脚本模式）解析执行：最后一条语句若是 Promise（例如脚本自己包了一层 async IIFE），
                // Jint 会等它完成并把它作为完成值——包装一层 async 函数反而会吞掉它，造成「3ms 就成功、日志全丢」。
                // 顶层 await / return 在脚本模式下是语法错误，解析失败再回退到 async IIFE 包装。
                var prepared = PrepareForEvaluation(script);
                var value = await engine.EvaluateAsync(prepared, cancellationToken);
                returnValue = ToReturnValue(value);
            }
            finally
            {
                localStorage.Flush();
            }
        }, cancellationToken);

        _logger.Log("JavaScript 脚本运行完毕");
        return returnValue;
    }

    /// <summary>
    ///     把 Jint 的完成值转成 CLR 对象，供宿主（MCP、编辑器）回显。
    /// </summary>
    private static object? ToReturnValue(JsValue value)
    {
        try
        {
            return value.IsUndefined() || value.IsNull() ? null : value.ToObject();
        }
        catch
        {
            // 循环引用、取不出 CLR 值的对象：退回字符串表示，别让「拿返回值」把整个运行搞崩
            return value.ToString();
        }
    }

    /// <summary>
    ///     解析脚本：先按原文解析，语法不支持顶层 await / return 时回退成 async IIFE 包装。
    /// </summary>
    /// <remarks>
    ///     解析不执行代码，所以失败重试没有副作用（不会跑两遍）。优先原文执行还有一个好处：脚本最后一条语句是
    ///     Promise 时它就是这个脚本的完成值，Jint 会等待并把它交给宿主，脚本自带的 IIFE 因此不需要再手动 return。
    /// </remarks>
    private static Prepared<Script> PrepareForEvaluation(string script)
    {
        try
        {
            return Engine.PrepareScript(script, "main.js");
        }
        catch (ScriptPreparationException)
        {
            return Engine.PrepareScript(WrapIntoAsyncFunction(script), "main.js");
        }
    }

    /// <summary>
    ///     把脚本包成 <c>(async () =&gt; { ... })()</c>，让顶层 await / return 能跑。
    /// </summary>
    private static string WrapIntoAsyncFunction(string script)
    {
        return "(async () => {\n" + script + "\n})()";
    }

    /// <summary>
    ///     运行 Blockly 项目
    /// </summary>
    /// <param name="project">项目实例</param>
    /// <param name="cancellationToken">中断 token</param>
    /// <param name="logSink">日志回流口，见 <see cref="RunJavaScript" />（例如把运行日志推给编辑器）</param>
    /// <exception cref="NotSupportedException">遇到不支持的项目会报这个错误</exception>
    /// <returns>脚本的完成值，见 <see cref="RunJavaScript" /></returns>
    public async Task<object?> RunBlocklyProject(Project project, CancellationToken cancellationToken = default,
                                                 Action<string, string>? logSink = null)
    {
        if (project.Type != ProjectsType.BlocklyAction)
            throw new NotSupportedException();

        _logger.Info($"正在运行 Blockly 项目 {project.Name}");
        var script = ProjectsConfigManager.LoadBlocklyProjectJs(project);
        return await RunJavaScript(script, cancellationToken, logSink);
    }

    /// <summary>
    ///     运行 JavaScript 项目
    /// </summary>
    /// <param name="project">项目实例</param>
    /// <param name="cancellationToken">中断 token</param>
    /// <param name="logSink">日志回流口，见 <see cref="RunJavaScript" />（例如把运行日志推给编辑器）</param>
    /// <exception cref="NotSupportedException">遇到不支持的项目会报这个错误</exception>
    /// <returns>脚本的完成值，见 <see cref="RunJavaScript" /></returns>
    public async Task<object?> RunJavaScriptProject(Project project, CancellationToken cancellationToken = default,
                                                    Action<string, string>? logSink = null)
    {
        if (project.Type != ProjectsType.JavaScriptAction)
            throw new NotSupportedException();

        _logger.Info($"正在运行 JavaScript 项目 {project.Name}");
        var script = ProjectsConfigManager.LoadJavaScriptProjectJs(project);
        return await RunJavaScript(script, cancellationToken, logSink);
    }

    /// <summary>
    ///     创建一个配置好的引擎
    /// </summary>
    /// <param name="cancellationToken">中断 token</param>
    /// <param name="logSink">日志回流口，见 <see cref="RunJavaScript" /></param>
    /// <param name="localStorage">脚本 localStorage 的后端，见 <see cref="ScriptLocalStorageProvider" /></param>
    private Engine CreateEngine(CancellationToken cancellationToken, Action<string, string>? logSink,
                                ScriptLocalStorageProvider localStorage)
    {
        var engine = new Engine(options =>
        {
            options.Constraints.PromiseTimeout = TimeSpan.Zero;
            options.LimitStatements(DefaultMaxStatements);
            options.Constraints.MaxRecursionDepth = DefaultMaxRecursionDepth;
            options.Constraints.StackOverflowGuard = true;
            options.ObserveCancellation(cancellationToken);

            options.UseWebApis(EnabledWebApiFeatures);

            // features
            options.UseConsole(new ScriptConsoleSink(logSink));
            options.UseStorage(localStorage, new InMemoryStorageProvider());
            options.UseFetch(fetch =>
            {
                fetch.MaxResponseBytes = FetchMaxResponseBytes;
                fetch.UserAgent = FetchDefaultUserAgent;
            });
        });

        var jsNamespace = new JavaScriptNamespace();
        engine.SetValue("logger", new ScriptLogger(_logger, logSink));
        engine.SetValue("callAction", jsNamespace.CallAction);
        engine.SetValue("getRuleState", jsNamespace.GetRuleState);
        engine.SetValue("getData", jsNamespace.GetData);
        return engine;
    }
}