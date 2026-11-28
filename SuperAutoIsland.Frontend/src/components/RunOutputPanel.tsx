import * as React from 'react';
import { Glyphs } from '../blockly/glyphs';

export type RunLogLine = {
    level: string;
    text: string;
};

type RunOutputPanelProps = {
    /** 是否显示 */
    open: boolean;
    /** 关闭（日志保留，下次运行/手动打开时还在） */
    onClose: () => void;
    /** 清空日志 */
    onClear: () => void;
    /** 状态栏文字 */
    status: string;
    logs: RunLogLine[];
};

/** 默认尺寸 560×320，可以被用户拖拽右下角调整 */
const PANEL_WIDTH = 560;
const PANEL_HEIGHT = 320;
/** 拖到再小也留得住标题栏与几行日志 */
const PANEL_MIN_WIDTH = 320;
const PANEL_MIN_HEIGHT = 160;
const MARGIN = 16;
/** 右下角是 40px 的缩放控件，面板默认落在它上面 */
const BOTTOM_OFFSET = MARGIN + 40 + MARGIN;

/** 窗口变窄/变矮时先缩到能放下的尺寸（宿主窗口可以拖得很小） */
const fitSize = (): PanelSize => ({
    width: Math.max(PANEL_MIN_WIDTH, Math.min(PANEL_WIDTH, window.innerWidth - MARGIN * 2)),
    height: Math.max(PANEL_MIN_HEIGHT, Math.min(PANEL_HEIGHT, window.innerHeight - MARGIN * 2)),
});

/** 日志级别 -> 行样式修饰符 */
const LEVEL_MODIFIER: Record<string, string> = {
    DEBUG: 'debug',
    INFO: 'info',
    WARN: 'warn',
    ERROR: 'error',
};

type PanelSize = { width: number; height: number };
type PanelPosition = { x: number; y: number };
type ResizeAxis = 'e' | 's' | 'se';

/**
 * 浮动的运行输出面板（Fluent 窗口样式）：标题栏可拖动，右/下/右下角可缩放，
 * 右上角清空 / 关闭
 *
 * 位置与尺寸只存在组件内部，被关掉时组件不卸载，所以拖到哪儿、拉多大下次还在原样。
 */
export default function RunOutputPanel({ open, onClose, onClear, status, logs }: RunOutputPanelProps) {
    const panelRef = React.useRef<HTMLDivElement>(null);
    const logBoxRef = React.useRef<HTMLDivElement>(null);
    const dragOffsetRef = React.useRef<{ x: number; y: number } | null>(null);
    const resizeRef = React.useRef<{
        axis: ResizeAxis;
        startX: number;
        startY: number;
        width: number;
        height: number;
        left: number;
        top: number;
    } | null>(null);
    const [position, setPosition] = React.useState<PanelPosition | null>(null);
    const [size, setSize] = React.useState<PanelSize>(fitSize);

    // 有新日志就滚到底
    React.useEffect(() => {
        const box = logBoxRef.current;
        if (box) {
            box.scrollTop = box.scrollHeight;
        }
    }, [logs, open]);

    // 视口变小后把尺寸和位置收回可视区
    React.useEffect(() => {
        if (!open) {
            return;
        }

        const clampToViewport = () => {
            setSize(previous => ({
                width: Math.max(PANEL_MIN_WIDTH, Math.min(previous.width, window.innerWidth - MARGIN * 2)),
                height: Math.max(PANEL_MIN_HEIGHT, Math.min(previous.height, window.innerHeight - MARGIN * 2)),
            }));
            setPosition(previous =>
                previous
                    ? {
                          x: Math.max(0, Math.min(previous.x, window.innerWidth - size.width - MARGIN)),
                          y: Math.max(0, Math.min(previous.y, window.innerHeight - size.height - MARGIN)),
                      }
                    : previous,
            );
        };

        window.addEventListener('resize', clampToViewport);
        return () => window.removeEventListener('resize', clampToViewport);
    }, [open, size.width, size.height]);

    if (!open) {
        return null;
    }

    /** 把面板钉成绝对坐标（第一次拖动或缩放时，从 right/bottom 锚点换算过来） */
    const pinPosition = (rect: DOMRect) => {
        const pinned = { x: rect.left, y: rect.top };
        setPosition(pinned);
        return pinned;
    };

    const handlePointerDown = (event: React.PointerEvent<HTMLDivElement>) => {
        // 标题栏上的按钮不参与拖动
        if ((event.target as HTMLElement).closest('button')) {
            return;
        }

        const rect = panelRef.current?.getBoundingClientRect();
        if (!rect) {
            return;
        }

        if (!position) {
            pinPosition(rect);
        }

        dragOffsetRef.current = { x: event.clientX - rect.left, y: event.clientY - rect.top };
        event.currentTarget.setPointerCapture(event.pointerId);
        event.preventDefault();
    };

    const handlePointerMove = (event: React.PointerEvent<HTMLDivElement>) => {
        const offset = dragOffsetRef.current;
        if (!offset) {
            return;
        }

        const maxX = Math.max(0, window.innerWidth - size.width);
        const maxY = Math.max(0, window.innerHeight - size.height);
        setPosition({
            x: Math.min(Math.max(0, event.clientX - offset.x), maxX),
            y: Math.min(Math.max(0, event.clientY - offset.y), maxY),
        });
    };

    const handlePointerUp = (event: React.PointerEvent<HTMLDivElement>) => {
        if (event.currentTarget.hasPointerCapture(event.pointerId)) {
            event.currentTarget.releasePointerCapture(event.pointerId);
        }

        dragOffsetRef.current = null;
    };

    const handleResizeDown = (axis: ResizeAxis) => (event: React.PointerEvent<HTMLDivElement>) => {
        const rect = panelRef.current?.getBoundingClientRect();
        if (!rect) {
            return;
        }

        // 从 right/bottom 锚点换成 left/top，缩放才有稳定的参照
        const anchor = position ?? pinPosition(rect);
        resizeRef.current = {
            axis,
            startX: event.clientX,
            startY: event.clientY,
            width: rect.width,
            height: rect.height,
            left: anchor.x,
            top: anchor.y,
        };
        event.currentTarget.setPointerCapture(event.pointerId);
        event.preventDefault();
        event.stopPropagation();
    };

    const handleResizeMove = (event: React.PointerEvent<HTMLDivElement>) => {
        const state = resizeRef.current;
        if (!state) {
            return;
        }

        if (state.axis !== 's') {
            const maxWidth = Math.max(PANEL_MIN_WIDTH, window.innerWidth - state.left);
            const width = Math.min(Math.max(PANEL_MIN_WIDTH, state.width + (event.clientX - state.startX)), maxWidth);
            setSize(previous => ({ ...previous, width }));
        }

        if (state.axis !== 'e') {
            const maxHeight = Math.max(PANEL_MIN_HEIGHT, window.innerHeight - state.top);
            const height = Math.min(
                Math.max(PANEL_MIN_HEIGHT, state.height + (event.clientY - state.startY)),
                maxHeight,
            );
            setSize(previous => ({ ...previous, height }));
        }

        event.preventDefault();
    };

    const handleResizeUp = (event: React.PointerEvent<HTMLDivElement>) => {
        if (event.currentTarget.hasPointerCapture(event.pointerId)) {
            event.currentTarget.releasePointerCapture(event.pointerId);
        }

        resizeRef.current = null;
    };

    return (
        <div
            ref={panelRef}
            className="sai-runoutput"
            style={{
                ...(position ? { left: position.x, top: position.y } : { right: MARGIN, bottom: BOTTOM_OFFSET }),
                width: size.width,
                height: size.height,
            }}
        >
            <div
                className="sai-runoutput__titlebar"
                onPointerDown={handlePointerDown}
                onPointerMove={handlePointerMove}
                onPointerUp={handlePointerUp}
                onPointerCancel={handlePointerUp}
            >
                <span className="sai-runoutput__title">运行输出</span>
                <span className="sai-runoutput__status" title={status}>
                    {status}
                </span>
                <span className="sai-runoutput__spacer" />
                <button type="button" className="sai-runoutput__action" title="清空日志" onClick={onClear}>
                    <span className="sai-runoutput__action-icon">{Glyphs.broom}</span>
                    <span>清空</span>
                </button>
                <button type="button" className="sai-runoutput__close" title="关闭" aria-label="关闭" onClick={onClose}>
                    {Glyphs.close}
                </button>
            </div>

            <div ref={logBoxRef} className="sai-runoutput__body">
                {logs.length === 0 ? (
                    <div className="sai-runoutput__empty">（暂无输出）</div>
                ) : (
                    logs.map((line, index) => (
                        <div
                            key={index}
                            className={
                                'sai-runoutput__line sai-runoutput__line--' + (LEVEL_MODIFIER[line.level] ?? 'info')
                            }
                        >
                            [{line.level}] {line.text}
                        </div>
                    ))
                )}
            </div>

            <div
                className="sai-runoutput__resize sai-runoutput__resize--e"
                onPointerDown={handleResizeDown('e')}
                onPointerMove={handleResizeMove}
                onPointerUp={handleResizeUp}
                onPointerCancel={handleResizeUp}
            />
            <div
                className="sai-runoutput__resize sai-runoutput__resize--s"
                onPointerDown={handleResizeDown('s')}
                onPointerMove={handleResizeMove}
                onPointerUp={handleResizeUp}
                onPointerCancel={handleResizeUp}
            />
            <div
                className="sai-runoutput__resize sai-runoutput__resize--se"
                onPointerDown={handleResizeDown('se')}
                onPointerMove={handleResizeMove}
                onPointerUp={handleResizeUp}
                onPointerCancel={handleResizeUp}
            />
        </div>
    );
}
