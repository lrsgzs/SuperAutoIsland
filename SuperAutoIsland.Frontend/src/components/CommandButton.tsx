/**
 * @fileoverview Fluent 命令栏按钮：左边 16px 图标、右边 12px 文字。
 *
 * 对应设计稿里的 `Command Bar / Command Bar Button`：透明底，悬停/按下用半透明
 * 填充，开关型命令（运行输出、背包）有按下态。
 */

export interface CommandButtonProps {
    /** Fluent 图标字形（见 blockly/glyphs.ts） */
    icon: string;
    /** 按钮文字 */
    label: string;
    /** 悬停提示，默认和文字相同 */
    title?: string;
    disabled?: boolean;
    /** 开关型命令的按下态 */
    pressed?: boolean;
    onClick?: () => void;
}

export default function CommandButton({ icon, label, title, disabled, pressed, onClick }: CommandButtonProps) {
    let className = 'sai-cmd';
    if (pressed) className += ' is-pressed';

    return (
        <button
            type="button"
            className={className}
            title={title ?? label}
            disabled={disabled}
            aria-pressed={pressed}
            onClick={onClick}
        >
            <span className="sai-cmd__icon" aria-hidden="true">
                {icon}
            </span>
            <span className="sai-cmd__label">{label}</span>
        </button>
    );
}
