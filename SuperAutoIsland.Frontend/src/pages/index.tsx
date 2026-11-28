/**
 * @fileoverview 编辑器页面：顶栏 + Blockly 外壳 + 运行输出面板。
 */

import * as React from 'react';
import { createRoot } from 'react-dom/client';
import '../styles/base.css';
import AppBar from '../components/AppBar';
import BlocklyContainer from '../components/BlocklyContainer';
import RunOutputPanel, { type RunLogLine } from '../components/RunOutputPanel';
import type { EditorHandle } from '../blockly';
import { applyTheme, watchSystemTheme } from '../theme/applyTheme';
import { createBlocklyTheme } from '../theme/blocklyTheme';

// 先把主题令牌写进 :root，避免首帧闪一下默认样式
applyTheme();

/**
 * 应用内嵌（Avalonia WebView）时窗口标题栏已经画了图标与标题，
 * 宿主会带 `?header=false` 让我们把这三样藏掉，只留命令栏。
 */
const SHOW_HEADER = new URLSearchParams(window.location.search).get('header') !== 'false';

/**
 * 离开页面（刷新 / 关标签页 / 跳转）时，如果工作区有未保存的改动就弹浏览器的确认框。
 *
 * 宿主（Avalonia WebView）自己在关窗时已经弹了退出确认，而且 WebView2 里的
 * `beforeunload` 弹框不可靠，所以宿主会带 `webview=true` 把这段逻辑关掉。
 */
const IN_WEBVIEW = new URLSearchParams(window.location.search).get('webview') === 'true';

function IndexPage() {
    const [logs, setLogs] = React.useState<RunLogLine[]>([]);
    const [status, setStatus] = React.useState('就绪');
    const [running, setRunning] = React.useState(false);
    const [outputOpen, setOutputOpen] = React.useState(false);
    const [backpackOpen, setBackpackOpen] = React.useState(false);
    const [projectName, setProjectName] = React.useState('');
    const [ready, setReady] = React.useState(false);

    const handleRef = React.useRef<EditorHandle | null>(null);

    const appendLog = React.useCallback((level: string, text: string) => {
        setLogs(previous => [...previous, { level, text }].slice(-500));
    }, []);

    // Blockly 注入完成：记住句柄，显示项目名
    const handleReady = React.useCallback((handle: EditorHandle) => {
        handleRef.current = handle;
        setProjectName(handle.project.name);
        setReady(true);
    }, []);

    // 背包除了顶栏按钮，还能点工作区 / 按 Esc 关掉，状态得跟着 Blockly 的实际状态走
    React.useEffect(() => {
        const syncBackpack = () => {
            const backpack = handleRef.current?.backpack;
            if (backpack) setBackpackOpen(backpack.isOpen());
        };

        // 点工作区关闭背包发生在 pointerdown 之后，等一帧再读
        const onPointerUp = () => window.setTimeout(syncBackpack, 0);

        window.addEventListener('pointerup', onPointerUp, true);
        window.addEventListener('keydown', onPointerUp, true);
        const timer = window.setInterval(syncBackpack, 250);

        return () => {
            window.removeEventListener('pointerup', onPointerUp, true);
            window.removeEventListener('keydown', onPointerUp, true);
            window.clearInterval(timer);
        };
    }, []);

    // 有未保存改动时，刷新/关页面先让浏览器弹一次确认（提示文案由浏览器决定，改不了）
    React.useEffect(() => {
        if (IN_WEBVIEW) return;

        const onBeforeUnload = (event: BeforeUnloadEvent) => {
            if (!handleRef.current?.isDirty()) return;
            event.preventDefault();
            // 老浏览器只认 returnValue
            event.returnValue = '';
        };

        window.addEventListener('beforeunload', onBeforeUnload);
        return () => window.removeEventListener('beforeunload', onBeforeUnload);
    }, []);

    // 系统主题变化时同步 Blockly 主题（CSS 令牌由 applyTheme 自己更新）
    React.useEffect(() => {
        return watchSystemTheme(() => {
            const workspace = handleRef.current?.workspace;
            if (workspace)
                workspace.setTheme(
                    createBlocklyTheme(document.documentElement.dataset.saiTheme === 'dark' ? 'dark' : 'light'),
                );
        });
    }, []);

    // 后端推送：运行日志 / 运行结果
    React.useEffect(() => {
        return window.saiOnServerPush(window.saiWS, message => {
            switch (message.type) {
                case 'log':
                    appendLog(String(message.level ?? 'INFO'), String(message.message ?? ''));
                    break;
                case 'runFinished':
                    setRunning(false);
                    if (message.cancelled) {
                        setStatus('已停止');
                    } else if (message.ok) {
                        setStatus('运行完成（' + String(message.elapsedMs) + 'ms）');
                    } else {
                        setStatus('运行失败');
                        appendLog('ERROR', String(message.error ?? '未知错误'));
                    }

                    break;
                case 'socketClosed':
                    setRunning(false);
                    setStatus('连接已断开：' + String(message.reason ?? ''));
                    break;
            }
        });
    }, [appendLog]);

    const saveCode = React.useCallback(async () => {
        const workspace = handleRef.current?.workspace;
        if (!workspace) return;

        try {
            await window.saveCode(workspace);
            handleRef.current?.markClean();
            setStatus('已保存');
            alert('保存成功');
        } catch (e) {
            console.error('保存失败', e);
            setStatus('保存失败');
            alert('保存失败 ' + String(e));
        }
    }, []);

    const runCode = React.useCallback(async () => {
        const workspace = handleRef.current?.workspace;
        if (!workspace) return;

        setLogs([]);
        setStatus('运行中…');
        setRunning(true);
        setOutputOpen(true);

        try {
            await window.runCode(workspace);
        } catch (e) {
            setRunning(false);
            setStatus('运行启动失败');
            appendLog('ERROR', String(e));
        }
    }, [appendLog]);

    const stopRun = React.useCallback(async () => {
        try {
            await window.stopRun();
            setStatus('正在停止…');
        } catch (e) {
            appendLog('ERROR', String(e));
        }
    }, [appendLog]);

    const toggleBackpack = React.useCallback(() => {
        const backpack = handleRef.current?.backpack;
        if (!backpack) return;

        if (backpack.isOpen()) {
            backpack.close();
            setBackpackOpen(false);
        } else {
            backpack.open();
            setBackpackOpen(true);
        }
    }, []);

    return (
        <div className="sai-app">
            <AppBar
                showHeader={SHOW_HEADER}
                projectName={projectName}
                ready={ready}
                running={running}
                outputOpen={outputOpen}
                backpackOpen={backpackOpen}
                onSave={saveCode}
                onRun={runCode}
                onStop={stopRun}
                onToggleOutput={() => setOutputOpen(open => !open)}
                onToggleBackpack={toggleBackpack}
            />

            <div className="sai-editor">
                <BlocklyContainer onReady={handleReady} />
            </div>

            <RunOutputPanel
                open={outputOpen}
                logs={logs}
                status={status}
                onClose={() => setOutputOpen(false)}
                onClear={() => setLogs([])}
            />
        </div>
    );
}

const dom = document.getElementById('app');
if (dom) {
    const root = createRoot(dom);
    root.render(<IndexPage />);
} else {
    throw new Error('Cannot find dom element #app');
}
