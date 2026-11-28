import * as Blockly from 'blockly';
import ModernTheme from '@blockly/theme-modern';
import { categoryBlockStyles } from '../blockly/utils/categoryColors';
import { themeTokens, UI_FONT_STACK, type ThemeMode } from './tokens';

/** 每种主题在 Blockly 注册表里的名字 */
export const BLOCKLY_THEME_NAMES: Record<ThemeMode, string> = {
    light: 'sai_light',
    dark: 'sai_dark',
};

const themeCache = new Map<ThemeMode, Blockly.Theme>();

/**
 * 按令牌生成 Blockly 主题
 *
 * 只动「外壳」相关的 componentStyles（工作区/工具区背景、滚动条、光标），
 * 积木本身的配色仍然来自各分类注册的 blockStyles（见 utils/categoryColors.ts），
 * 这样积木渲染和现在的样子完全一致。
 *
 * @param mode 主题模式
 */
export function createBlocklyTheme(mode: ThemeMode): Blockly.Theme {
    const cached = themeCache.get(mode);
    if (cached) {
        return cached;
    }

    const tokens = themeTokens[mode];
    const theme = Blockly.Theme.defineTheme(BLOCKLY_THEME_NAMES[mode], {
        base: ModernTheme,
        name: BLOCKLY_THEME_NAMES[mode],
        blockStyles: categoryBlockStyles,
        // 积木文字/下拉菜单/输入框这些 Blockly 自己写进 CSS 的字体，跟着界面字体走，
        // 否则画布上还是 Blockly 默认的 "Helvetica Neue", "Segoe UI" 那一套
        fontStyle: { family: UI_FONT_STACK },
        componentStyles: {
            // 工作区背景交给 React 画的卡片，Blockly 这边保持透明（否则会盖住 Mica 底）
            workspaceBackgroundColour: 'transparent',
            // 分类栏必须不透明：Blockly 会把它写成 div 的内联 style，
            // 用 transparent 的话 SVG 画布上的积木会从分类文字下面透出来
            toolboxBackgroundColour: tokens.blockly.toolboxBackgroundColour,
            toolboxForegroundColour: tokens.blockly.textColour,
            // flyout 是浮层，必须有底色挡住下面的画布积木（设计稿里是接近卡片白的一层）
            flyoutBackgroundColour: tokens.blockly.flyoutBackgroundColour,
            flyoutForegroundColour: tokens.blockly.textColour,
            flyoutOpacity: 1,
            scrollbarColour: tokens.blockly.scrollbarColour,
            scrollbarOpacity: 0.3,
            insertionMarkerColour: tokens.blockly.textColour,
            insertionMarkerOpacity: 0.3,
            markerColour: tokens.blockly.accentColour,
            cursorColour: tokens.blockly.accentColour,
            selectedGlowColour: tokens.blockly.accentColour,
            selectedGlowOpacity: 0.3,
        },
    });

    themeCache.set(mode, theme);
    return theme;
}
