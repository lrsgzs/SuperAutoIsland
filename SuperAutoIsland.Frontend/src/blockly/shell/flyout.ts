import * as Blockly from 'blockly';

/** 垂直 flyout 在注册表里的名字（注入时通过 plugins 指定） */
export const SAI_VERTICAL_FLYOUT = 'sai_vertical';

/**
 * 只调整间距的垂直 flyout。
 *
 * 布局、滚动、拖拽预览全部沿用 Blockly 的原生实现，这里只覆写几个
 * 在构造函数里赋值的「常量」字段：设计稿要求积木离左边 16px、积木之间
 * 横 16px 竖 8px、面板本身是方的（没有圆角）。
 *
 * 注意：这些字段是基类实例字段，子类的字段初始化在 `super()` 之后执行，
 * 所以必须在类的顶层声明（不能放构造函数里）。
 */
export class SaiVerticalFlyout extends Blockly.VerticalFlyout {
    /** 积木离 flyout 左边缘的距离（Blockly 另外还会偏移 8px，实际落点 24） */
    override readonly MARGIN = 8;
    /** 积木之间的水平间距 */
    override readonly GAP_X = 16;
    /** 积木之间的垂直间距 */
    override readonly GAP_Y = 8;
    /** 背景已由外层卡片负责，不需要圆角 */
    override CORNER_RADIUS = 0;
}

Blockly.registry.register(Blockly.registry.Type.FLYOUTS_VERTICAL_TOOLBOX, SAI_VERTICAL_FLYOUT, SaiVerticalFlyout);
