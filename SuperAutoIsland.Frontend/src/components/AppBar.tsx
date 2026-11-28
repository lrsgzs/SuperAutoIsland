/**
 * @fileoverview 顶栏：48px 高，左侧应用图标 / 标题 / 项目名，右侧 Fluent 命令按钮组。
 *
 * 设计稿里命令按「保存 | 运行 停止 运行输出 | 背包」分组，组之间是竖分隔线。
 * 运行状态文字不在这里显示，仍然只在运行输出面板里（见 RunOutputPanel）。
 */

import CommandButton from './CommandButton';
import { Glyphs } from '../blockly/glyphs';

export interface AppBarProps {
    /**
     * 是否显示应用图标 / 标题 / 项目名
     *
     * 应用内嵌（Avalonia 窗口已经有标题栏）时宿主会带 `?header=false`，
     * 这里只藏这三样，命令按钮仍然保留。
     */
    showHeader: boolean;
    /** 后端回传的项目名，拿不到时显示占位文字 */
    projectName: string;
    /** 编辑器是否已经注入完成（没完成时背包命令不可用） */
    ready: boolean;
    running: boolean;
    outputOpen: boolean;
    backpackOpen: boolean;
    onSave: () => void;
    onRun: () => void;
    onStop: () => void;
    onToggleOutput: () => void;
    onToggleBackpack: () => void;
}

export default function AppBar({
    showHeader,
    projectName,
    ready,
    running,
    outputOpen,
    backpackOpen,
    onSave,
    onRun,
    onStop,
    onToggleOutput,
    onToggleBackpack,
}: AppBarProps) {
    return (
        <header className="sai-appbar">
            {showHeader ? (
                <>
                    <img className="sai-appbar__icon" src="/favicon.ico" alt="" />

                    <span className="sai-appbar__title">SAI-Blockly 编辑器</span>

                    <span className="sai-appbar__project" title={projectName}>
                        {projectName || '未命名项目'}
                    </span>
                </>
            ) : null}

            <span className="sai-appbar__spacer" />

            <div className="sai-appbar__commands">
                <CommandButton icon={Glyphs.save} label="保存" onClick={onSave} />
                <span className="sai-appbar__sep" role="separator" aria-orientation="vertical" />
                <CommandButton
                    icon={Glyphs.play}
                    label={running ? '运行中' : '运行'}
                    disabled={running}
                    onClick={onRun}
                />
                <CommandButton icon={Glyphs.stop} label="停止" disabled={!running} onClick={onStop} />
                <CommandButton
                    icon={Glyphs.panelBottom}
                    label="运行输出"
                    pressed={outputOpen}
                    onClick={onToggleOutput}
                />
                <span className="sai-appbar__sep" role="separator" aria-orientation="vertical" />
                <CommandButton
                    icon={Glyphs.backpack}
                    label="背包"
                    title="背包（收藏的积木）"
                    disabled={!ready}
                    pressed={backpackOpen}
                    onClick={onToggleBackpack}
                />
            </div>
        </header>
    );
}
