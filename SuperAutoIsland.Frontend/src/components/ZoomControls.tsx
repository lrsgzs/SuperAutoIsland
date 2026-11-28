/**
 * @fileoverview 工作区右下角的缩放按钮。
 *
 * 设计稿是三个 40px 圆形浮起按钮（缩小 / 放大 / 适应），Blockly 自带的缩放控件
 * 已经用 `zoom: { controls: false }` 关掉，这里直接调 WorkspaceSvg 的 API。
 */

import { Glyphs } from '../blockly/glyphs';

export interface ZoomControlsProps {
    onZoomOut: () => void;
    onZoomIn: () => void;
    onFit: () => void;
}

export default function ZoomControls({ onZoomOut, onZoomIn, onFit }: ZoomControlsProps) {
    return (
        <div className="sai-zoom">
            <button type="button" className="sai-zoom__btn" title="缩小" aria-label="缩小" onClick={onZoomOut}>
                {Glyphs.zoomOut}
            </button>
            <button type="button" className="sai-zoom__btn" title="放大" aria-label="放大" onClick={onZoomIn}>
                {Glyphs.zoomIn}
            </button>
            <button type="button" className="sai-zoom__btn" title="适应画布" aria-label="适应画布" onClick={onFit}>
                {Glyphs.fit}
            </button>
        </div>
    );
}
