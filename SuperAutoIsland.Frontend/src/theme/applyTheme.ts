import { resolveThemeMode, themeTokens, type ThemeMode } from './tokens';

/** 已经写进 DOM 的主题（null 表示还没初始化） */
let appliedMode: ThemeMode | null = null;

/**
 * 把主题令牌写到 `document.documentElement` 上
 *
 * 只改 `data-sai-theme` 与一组 `--sai-*` 变量，具体长什么样全在 base.css 里，
 * 所以切换主题不用重建 React 树。
 *
 * @param mode 目标主题，默认按 URL / 系统偏好决定
 * @returns 实际生效的主题
 */
export function applyTheme(mode: ThemeMode = resolveThemeMode()): ThemeMode {
    const root = document.documentElement;
    const tokens = themeTokens[mode];

    root.dataset.saiTheme = mode;
    root.style.colorScheme = mode;

    for (const [name, value] of Object.entries(tokens.cssVars)) {
        root.style.setProperty(name, value);
    }

    appliedMode = mode;
    return mode;
}

/** 读当前生效的主题（还没初始化时会顺手初始化一次） */
export function currentThemeMode(): ThemeMode {
    if (appliedMode === null) return applyTheme();
    return appliedMode;
}

/**
 * 跟随系统主题变化
 *
 * URL 里显式写了 `?dark=dark|light` 时以 URL 为准，不跟随系统；
 * `?dark=auto` 或不写则跟随系统。
 *
 * @param onChange 主题变化后的回调
 * @returns 取消订阅的函数
 */
export function watchSystemTheme(onChange: (mode: ThemeMode) => void): () => void {
    const flag = new URLSearchParams(window.location.search).get('dark');
    const forced = flag === 'dark' || flag === 'light' || flag === 'true' || flag === 'false';
    if (forced || typeof window.matchMedia !== 'function') {
        return () => undefined;
    }

    const media = window.matchMedia('(prefers-color-scheme: dark)');
    const handler = () => onChange(applyTheme());

    media.addEventListener('change', handler);
    return () => media.removeEventListener('change', handler);
}
