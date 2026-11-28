/**
 * @fileoverview 命令行按钮与缩放控件用的 Fluent 图标字形。
 *
 * 码位逐一对齐 Figma 设计稿 `BlocklyEditor-2`（页面「~Blockly」）：
 * - 命令栏：AppBar / AppBar-Content / Commands / Command Bar / Command Bar Button / Icon & Text / Icon wrapper / Icon
 * - 缩放：Editor / Blockly / Blocks / Workspace / ScaleControls / Button / Button / Icon
 * - 运行输出面板：RunOutput / Title Bar（清空按钮与关闭按钮）
 * 设计稿用到的就是这几颗，不要再按语义“换个更合适的”图标。
 * 字体通过 base.css 里的 `@font-face "Fluent System Icons"` 加载。
 */
export const Glyphs = {
    /** ic_fluent_arrow_download_20_regular（设计稿「保存」） */
    save: '\uE0D3',
    /** ic_fluent_play_20_regular（设计稿「运行」） */
    play: '\uEDB9',
    /** ic_fluent_pause_20_regular（设计稿「停止」用的暂停字形） */
    stop: '\uEC91',
    /** ic_fluent_backpack_20_regular（设计稿「背包」） */
    backpack: '\uE1B9',
    /** ic_fluent_window_console_20_regular（设计稿「运行输出」） */
    panelBottom: '\uF499',
    /** ic_fluent_zoom_in_20_regular */
    zoomIn: '\uF4D1',
    /** ic_fluent_zoom_out_20_regular */
    zoomOut: '\uF4D3',
    /** ic_fluent_equal_circle_20_regular（设计稿「适应画布」） */
    fit: '\uE7FB',
    /** ic_fluent_broom_20_regular（设计稿「清空」） */
    broom: '\uE2C2',
    /** ic_fluent_dismiss_20_regular（设计稿标题栏关闭按钮；设计稿用的是 Segoe 的 ChromeClose 码位，本地字体对应这颗） */
    close: '\uE671',
} as const;
