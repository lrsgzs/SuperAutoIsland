/**
 * @fileoverview Blockly 编辑器外壳。
 *
 * 分工：积木、flyout、拖拽、滚轮缩放全部由 Blockly 原生渲染；这里只提供
 * ① 工作区卡片背景（Blockly.inject 会清空目标容器，所以卡片必须是兄弟节点）
 * ② flyout 那一列的提升阴影（SVG 里画不出来，用 HTML 层叠在下面）
 * ③ 右下角的缩放按钮。
 */

import { useEffect, useRef } from 'react';
import type { WorkspaceSvg } from 'blockly';
import { injectBlockly, type EditorHandle } from '../blockly';
import ZoomControls from './ZoomControls';

/**
 * 分类列表宽度是内容自适应的（240~320px），工作区卡片要跟着它的实际宽度往右让位，
 * 同时通知 Blockly 重新量一次 toolbox 宽度，flyout 才会贴到新的边线上。
 */
function trackToolboxWidth(shell: HTMLElement, host: HTMLElement, workspace: WorkspaceSvg): () => void {
    const toolbox = host.querySelector<HTMLElement>('.blocklyToolbox');
    if (!toolbox) return () => undefined;

    let lastWidth = -1;
    const sync = () => {
        const width = Math.round(toolbox.getBoundingClientRect().width);
        if (width <= 0 || width === lastWidth) return;
        lastWidth = width;
        shell.style.setProperty('--sai-toolbox-width', `${width}px`);
        workspace.resize();
    };

    sync();
    const observer = new ResizeObserver(sync);
    observer.observe(toolbox);

    return () => observer.disconnect();
}

/**
 * 让打开的 flyout "浮"起来。
 *
 * Blockly 的 flyout 背景是 SVG 里的 <rect>，CSS 的 filter / box-shadow 在它身上
 * 要么不生效、要么被 SVG 裁掉，所以阴影改由一层 HTML 兄弟节点画：位置和尺寸直接
 * 抄当前打开的那个 flyout 的矩形。
 *
 * 注意有两个 flyout：分类 flyout 贴着左边，背包 flyout 贴着右边（而且是打开背包时
 * 才创建的），所以这里要监视全部 .blocklyFlyout，并且按左右方向翻阴影。
 */
function trackFlyouts(shell: HTMLElement, host: HTMLElement): () => void {
    const shadow = shell.querySelector<HTMLElement>('.sai-blockly__flyout-shadow');
    if (!shadow) return () => undefined;

    const observed = new Map<Element, { resize: ResizeObserver; mutation: MutationObserver }>();
    let frame = 0;

    const layout = () => {
        const shellRect = shell.getBoundingClientRect();
        const opened = Array.from(host.querySelectorAll<SVGGraphicsElement>('.blocklyFlyout'))
            .map(element => ({ element, rect: element.getBoundingClientRect() }))
            .filter(({ rect }) => rect.width > 1 && rect.height > 1);

        if (opened.length === 0) {
            shadow.classList.remove('is-visible', 'is-right');
            return;
        }

        // 分类 flyout 与背包 flyout 不会同时是主角，取最宽的那个
        const target = opened.reduce((a, b) => (b.rect.width > a.rect.width ? b : a));
        const { rect } = target;
        const onRightHalf = rect.left - shellRect.left > shellRect.width / 2;

        shadow.classList.add('is-visible');
        shadow.classList.toggle('is-right', onRightHalf);
        shadow.style.left = `${Math.round(rect.left - shellRect.left)}px`;
        shadow.style.top = `${Math.round(rect.top - shellRect.top)}px`;
        shadow.style.width = `${Math.round(rect.width)}px`;
        shadow.style.height = `${Math.round(rect.height)}px`;
    };

    const schedule = () => {
        if (frame) return;
        frame = requestAnimationFrame(() => {
            frame = 0;
            layout();
        });
    };

    const observe = (element: Element) => {
        if (observed.has(element)) return;
        const resize = new ResizeObserver(schedule);
        resize.observe(element);
        // 切换分类只改 display / 重新布局，不一定触发 ResizeObserver
        const mutation = new MutationObserver(schedule);
        mutation.observe(element, { attributes: true, attributeFilter: ['style', 'display', 'class'] });
        observed.set(element, { resize, mutation });
    };

    const scan = () => {
        host.querySelectorAll('.blocklyFlyout').forEach(observe);
        schedule();
    };

    // 背包 flyout 是打开背包时才插进来的，所以还要盯住新节点
    const hostObserver = new MutationObserver(scan);
    hostObserver.observe(host, { childList: true, subtree: true });
    window.addEventListener('resize', schedule);
    scan();

    return () => {
        if (frame) cancelAnimationFrame(frame);
        hostObserver.disconnect();
        observed.forEach(({ resize, mutation }) => {
            resize.disconnect();
            mutation.disconnect();
        });
        observed.clear();
        window.removeEventListener('resize', schedule);
        shadow.classList.remove('is-visible', 'is-right');
    };
}

export interface BlocklyContainerProps {
    /** 注入完成、项目存档载入之后回调 */
    onReady?: (handle: EditorHandle) => void;
    /** 注入失败时回调（调用方要把启动遮罩撤掉，别让它一直转圈） */
    onInitError?: (error: unknown) => void;
}

export default function BlocklyContainer({ onReady, onInitError }: BlocklyContainerProps) {
    const shellRef = useRef<HTMLDivElement>(null);
    const hostRef = useRef<HTMLDivElement>(null);
    const handleRef = useRef<EditorHandle | null>(null);
    const onReadyRef = useRef(onReady);
    onReadyRef.current = onReady;
    const onInitErrorRef = useRef(onInitError);
    onInitErrorRef.current = onInitError;

    useEffect(() => {
        const host = hostRef.current;
        if (!host) return;

        const shell = shellRef.current;

        let disposed = false;
        let stopTracking: (() => void) | null = null;
        let stopFlyouts: (() => void) | null = null;

        injectBlockly(host)
            .then(handle => {
                if (disposed) return;
                handleRef.current = handle;
                onReadyRef.current?.(handle);
                if (shell) stopTracking = trackToolboxWidth(shell, host, handle.workspace);
                if (shell) stopFlyouts = trackFlyouts(shell, host);
            })
            .catch((error: unknown) => {
                console.error('[SAI] Blockly 初始化失败', error);
                if (!disposed) onInitErrorRef.current?.(error);
            });

        return () => {
            disposed = true;
            stopTracking?.();
            stopFlyouts?.();
        };
    }, []);

    return (
        <div className="sai-blockly" ref={shellRef}>
            <div className="sai-blockly__card" aria-hidden="true" />
            <div className="sai-blockly__flyout-shadow" aria-hidden="true" />
            <div ref={hostRef} className="sai-blockly__host" />
            <ZoomControls
                onZoomOut={() => handleRef.current?.workspace.zoomCenter(-1)}
                onZoomIn={() => handleRef.current?.workspace.zoomCenter(1)}
                onFit={() => handleRef.current?.workspace.zoomToFit()}
            />
        </div>
    );
}
