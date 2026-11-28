/**
 * @fileoverview 界面设计令牌。
 *
 * 取值来自 Figma 稿 `BlocklyEditor-2`（浅色）与 `BlocklyEditor-2-Dark`（深色），
 * 命名沿用 Fluent 2 的语义（Text / Fill / Stroke / Layer / Accent），
 * 但统一加 `--sai-` 前缀，避免和 Tailwind / Blockly 自带的变量撞名。
 *
 * 切换方式：URL 查询 `?dark=dark|light|auto` > 系统 prefers-color-scheme > 浅色。
 */

export type ThemeMode = 'light' | 'dark';

/**
 * 界面字体：HarmonyOS Sans 优先，其次微软雅黑，再次 Noto Sans SC，最后掉到浏览器默认 sans-serif。
 * 只点名这一次，CSS / JS 里一律用 `--sai-font-ui`，不要再各自硬编码字体栈。
 */
export const UI_FONT_STACK =
    '"HarmonyOS Sans SC", "HarmonyOS Sans", "Microsoft YaHei", "微软雅黑", "Noto Sans SC", "Noto Sans CJK SC", sans-serif';

/** 等宽字体：颜色色码这类需要逐字对齐的文本用 */
export const MONO_FONT_STACK = '"Cascadia Mono", "Consolas", ui-monospace, "Courier New", monospace';

/** 一套主题需要的东西 */
export interface ThemeTokens {
    mode: ThemeMode;
    /** 写到 :root 上的 CSS 变量（变量名 -> 值） */
    cssVars: Record<string, string>;
    /** Blockly 主题要的是具体色值（会写进 SVG 属性 / 生成的 CSS 规则，不能塞 CSS 变量） */
    blockly: {
        textColour: string;
        scrollbarColour: string;
        accentColour: string;
        /** flyout 底色（会写进 SVG 的 fill 属性，必须是不透明/半透明的实际色值） */
        flyoutBackgroundColour: string;
        /**
         * 分类栏底色。Blockly 会把它写成分类栏 div 的**内联** style，
         * 所以必须是具体色值，且必须不透明——否则拖到左侧的积木会从分类文字下面透出来。
         */
        toolboxBackgroundColour: string;
    };
}

/** 浅色：设计稿 BlocklyEditor-2 的实际取值 */
export const lightThemeTokens: ThemeTokens = {
    mode: 'light',
    cssVars: {
        '--sai-font-ui': UI_FONT_STACK,
        '--sai-font-mono': MONO_FONT_STACK,
        // 窗口底：设计稿是 #f3f3f3 上叠 Mica 背景模糊，WebView 里用纯色近似
        '--sai-app-background': '#f3f3f3',
        '--sai-text-primary': 'rgba(0, 0, 0, 0.8956)',
        '--sai-text-secondary': 'rgba(0, 0, 0, 0.6063)',
        '--sai-text-tertiary': 'rgba(0, 0, 0, 0.4458)',
        '--sai-text-on-accent': '#ffffff',
        '--sai-accent': '#005fb8',
        '--sai-accent-secondary': 'rgba(0, 95, 184, 0.9)',
        '--sai-accent-tertiary': 'rgba(0, 95, 184, 0.8)',
        '--sai-divider': 'rgba(0, 0, 0, 0.0803)',
        '--sai-card-stroke': 'rgba(0, 0, 0, 0.0578)',
        // 半透明白：设计稿里工作区卡片是 50% 白叠在 Mica 上
        '--sai-layer-fill': 'rgba(255, 255, 255, 0.5)',
        '--sai-layer-fill-strong': 'rgba(255, 255, 255, 0.7)',
        '--sai-control-fill': 'rgba(255, 255, 255, 0.7)',
        '--sai-control-fill-hover': 'rgba(249, 249, 249, 0.5)',
        // 实心控件底（右下角缩放按钮要 solid，不跟着工作区透出来）
        '--sai-control-fill-solid': '#ffffff',
        '--sai-control-fill-solid-hover': '#f7f7f7',
        '--sai-control-stroke': 'rgba(0, 0, 0, 0.0578)',
        '--sai-control-stroke-secondary': 'rgba(0, 0, 0, 0.161)',
        '--sai-control-strong-stroke': 'rgba(0, 0, 0, 0.447)',
        // 浮出层（颜色选择器 / 图标选择器 / 提示）的底板
        '--sai-popup-fill': '#f9f9f9',
        // 积木栏浮层：接近卡片的白色但不透明，挡住下面的积木
        '--sai-flyout-fill': 'rgba(249, 249, 249, 0.96)',
        // 取自设计文件样式 Fill Color/Subtle/Secondary · Tertiary（#000000 @ 3.73% / 2.41%）
        '--sai-subtle-hover': 'rgba(0, 0, 0, 0.0373)',
        '--sai-subtle-pressed': 'rgba(0, 0, 0, 0.0241)',
        '--sai-focus-stroke': 'rgba(0, 0, 0, 0.8956)',
        '--sai-control-shadow': '0 2px 4px rgba(0, 0, 0, 0.06)',
        // 浮动窗口（运行输出面板）：Mica 底 + 外描边 + Fluent 窗口阴影
        '--sai-window-fill': 'rgba(243, 243, 243, 0.82)',
        '--sai-surface-stroke': 'rgba(117, 117, 117, 0.4)',
        // 浮层（flyout / 右键菜单）：Fluent 的 AcrylicInAppFillColorDefault + SurfaceStrokeColorFlyout
        '--sai-flyout-surface': 'rgba(249, 249, 249, 0.96)',
        // 右键菜单：WinUI 是 MenuFlyoutPresenterBackground = AcrylicInAppFillColorDefault，
        // WebView 里没有真 acrylic，用更透一点的 tint + backdrop-filter 模拟磨砂
        '--sai-menu-fill': 'rgba(249, 249, 249, 0.88)',
        // 设计文件效果样式 "Blur / Acrylic"：BACKGROUND_BLUR radius 60
        '--sai-menu-blur': 'blur(60px) saturate(1.4)',
        '--sai-flyout-stroke': 'rgba(0, 0, 0, 0.059)',
        '--sai-flyout-shadow': '0 8px 16px rgba(0, 0, 0, 0.14)',
        '--sai-window-shadow': '0 2px 21px rgba(0, 0, 0, 0.22), 0 32px 64px rgba(0, 0, 0, 0.28)',
        // 日志级别色（Fluent 的 Warning / Danger 文本色）
        '--sai-warning': '#9d5d00',
        '--sai-danger': '#c42b1c',
    },
    blockly: {
        textColour: 'rgba(0, 0, 0, 0.8956)',
        scrollbarColour: 'rgba(0, 0, 0, 0.4)',
        accentColour: '#005fb8',
        flyoutBackgroundColour: 'rgba(249, 249, 249, 0.96)',
        toolboxBackgroundColour: '#f3f3f3',
    },
};

/**
 * 深色：先按深色稿把令牌备齐，UI 细节还没打磨（本次只做浅色外观）。
 * 结构上和浅色完全一致，所以 `?dark=true` 已经能整页切换。
 */
export const darkThemeTokens: ThemeTokens = {
    mode: 'dark',
    cssVars: {
        '--sai-font-ui': UI_FONT_STACK,
        '--sai-font-mono': MONO_FONT_STACK,
        '--sai-app-background': '#202020',
        '--sai-text-primary': '#ffffff',
        '--sai-text-secondary': 'rgba(255, 255, 255, 0.786)',
        '--sai-text-tertiary': 'rgba(255, 255, 255, 0.545)',
        '--sai-text-on-accent': '#000000',
        '--sai-accent': '#60cdff',
        '--sai-accent-secondary': 'rgba(96, 205, 255, 0.9)',
        '--sai-accent-tertiary': 'rgba(96, 205, 255, 0.8)',
        '--sai-divider': 'rgba(255, 255, 255, 0.0837)',
        '--sai-card-stroke': 'rgba(0, 0, 0, 0.1)',
        '--sai-layer-fill': 'rgba(58, 58, 58, 0.3)',
        '--sai-layer-fill-strong': 'rgba(58, 58, 58, 0.5)',
        '--sai-control-fill': 'rgba(255, 255, 255, 0.0605)',
        '--sai-control-fill-hover': 'rgba(255, 255, 255, 0.0837)',
        '--sai-control-fill-solid': '#2b2b2b',
        '--sai-control-fill-solid-hover': '#323232',
        '--sai-control-stroke': 'rgba(0, 0, 0, 0.1)',
        '--sai-control-stroke-secondary': 'rgba(255, 255, 255, 0.1019)',
        '--sai-control-strong-stroke': 'rgba(255, 255, 255, 0.5442)',
        '--sai-popup-fill': '#2c2c2c',
        '--sai-flyout-fill': 'rgba(43, 43, 43, 0.96)',
        // 深色稿：Fill Color/Subtle/Secondary · Tertiary（#ffffff @ 6.05% / 4.19%）
        '--sai-subtle-hover': 'rgba(255, 255, 255, 0.0605)',
        '--sai-subtle-pressed': 'rgba(255, 255, 255, 0.0419)',
        '--sai-focus-stroke': '#ffffff',
        '--sai-control-shadow': '0 2px 4px rgba(0, 0, 0, 0.24)',
        '--sai-window-fill': 'rgba(32, 32, 32, 0.84)',
        '--sai-surface-stroke': 'rgba(117, 117, 117, 0.4)',
        '--sai-flyout-surface': 'rgba(43, 43, 43, 0.96)',
        '--sai-menu-fill': 'rgba(44, 44, 44, 0.88)',
        '--sai-menu-blur': 'blur(60px) saturate(1.4)',
        '--sai-flyout-stroke': 'rgba(0, 0, 0, 0.2)',
        '--sai-flyout-shadow': '0 8px 16px rgba(0, 0, 0, 0.26)',
        '--sai-window-shadow': '0 2px 21px rgba(0, 0, 0, 0.36), 0 32px 64px rgba(0, 0, 0, 0.44)',
        '--sai-warning': '#fce100',
        '--sai-danger': '#ff99a4',
    },
    blockly: {
        textColour: '#ffffff',
        scrollbarColour: 'rgba(255, 255, 255, 0.4)',
        accentColour: '#60cdff',
        flyoutBackgroundColour: 'rgba(43, 43, 43, 0.96)',
        toolboxBackgroundColour: '#202020',
    },
};

/** 两套主题 */
export const themeTokens: Record<ThemeMode, ThemeTokens> = {
    light: lightThemeTokens,
    dark: darkThemeTokens,
};

/** 判断字符串是不是受支持的主题名 */
export function isThemeMode(value: string | null): value is ThemeMode {
    return value === 'light' || value === 'dark';
}

/**
 * 决定当前该用哪套主题
 *
 * 优先级：URL 查询 `?dark=dark|light|auto`（兼容旧的 `true|false`）> 系统默认 > 浅色。
 *
 * @param search 查询串（默认取当前地址栏，方便测试时传固定值）
 */
export function resolveThemeMode(search?: string): ThemeMode {
    const query = new URLSearchParams(search ?? window.location.search);
    const flag = query.get('dark');
    if (flag === 'dark' || flag === 'true') return 'dark';
    if (flag === 'light' || flag === 'false') return 'light';

    const prefersDark =
        typeof window.matchMedia === 'function' && window.matchMedia('(prefers-color-scheme: dark)').matches;
    return prefersDark ? 'dark' : 'light';
}
