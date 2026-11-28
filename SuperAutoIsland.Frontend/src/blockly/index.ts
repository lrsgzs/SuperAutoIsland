import type { Block } from 'blockly';
import * as Blockly from 'blockly';
import { type JavascriptGenerator, javascriptGenerator, Order } from 'blockly/javascript';
import { toolbox } from './toolbox';
import blocklyLangZhHans from './langs/zh-hans';

import { textMultiline } from '@blockly/field-multilineinput';
import { shadowBlockConversionChangeListener } from '@blockly/shadow-block-converter';
import { createBlocklyTheme } from '../theme/blocklyTheme';
import { resolveThemeMode } from '../theme/tokens';
import { SAI_VERTICAL_FLYOUT } from './shell/flyout';
import '@blockly/field-date';
import { installBackpack } from './utils/backpackStorage';
import type { Backpack } from '@blockly/workspace-backpack';
import './fields/FieldTime';
import { FieldColor } from './fields/FieldColor';
import { FieldIcon } from './fields/FieldIcon';
import { FieldIconPicker } from './fields/FieldIconPicker';
import { postSetupCategory, preSetupCategory } from './utils/quickSetup';
import { CategoryGlyph } from './utils/toolboxCategory';
import { addLabel } from './utils/blockGenerator';
import { onServerPush, wsWaitMessage } from './utils/wsUtils';
import { v4 as uuid } from 'uuid';
import './types/extraData.d.ts';

import * as prettier from 'prettier/standalone';
import * as prettierEstreePlugin from 'prettier/plugins/estree';
import * as prettierBabelPlugin from 'prettier/plugins/babel';
import { addV2Block, type CategoryContent } from './utils/v2Generator';
import { installTextQuotingFix } from './utils/textQuoting';

Blockly.fieldRegistry.register('field_icon', FieldIcon);
Blockly.fieldRegistry.register('field_icon_picker', FieldIconPicker);
Blockly.fieldRegistry.register('field_colour', FieldColor);
Blockly.fieldRegistry.register('field_colour_hsv_sliders', FieldColor);

const ws = new WebSocket('/');
await new Promise(resolve => {
    setTimeout(resolve, 500);
});

const data = await wsWaitMessage<{ blocksString: string }>(ws, { type: 'getCategories' });
window.extraBlocks = JSON.parse(data.blocksString) as CategoryContent[];
window.saiWS = ws;
window.saiWaitMessage = wsWaitMessage;

// modify procedures interaction
javascriptGenerator.forBlock['procedures_defreturn'] = function (block: Block, generator: JavascriptGenerator) {
    // Define a procedure with a return value.
    const funcName = generator.getProcedureName(block.getFieldValue('NAME'));
    let xfix1 = '';
    if (generator.STATEMENT_PREFIX) {
        xfix1 += generator.injectId(generator.STATEMENT_PREFIX, block);
    }
    if (generator.STATEMENT_SUFFIX) {
        xfix1 += generator.injectId(generator.STATEMENT_SUFFIX, block);
    }
    if (xfix1) {
        xfix1 = generator.prefixLines(xfix1, generator.INDENT);
    }
    let loopTrap = '';
    if (generator.INFINITE_LOOP_TRAP) {
        loopTrap = generator.prefixLines(generator.injectId(generator.INFINITE_LOOP_TRAP, block), generator.INDENT);
    }
    let branch = '';
    if (block.getInput('STACK')) {
        // The 'procedures_defreturn' block might not have a STACK input.
        branch = generator.statementToCode(block, 'STACK');
    }
    let returnValue = '';
    if (block.getInput('RETURN')) {
        // The 'procedures_defnoreturn' block (which shares this code)
        // does not have a RETURN input.
        returnValue = generator.valueToCode(block, 'RETURN', Order.NONE) || '';
    }
    let xfix2 = '';
    if (branch && returnValue) {
        // After executing the function body, revisit this block for the return.
        xfix2 = xfix1;
    }
    if (returnValue) {
        returnValue = generator.INDENT + 'return ' + returnValue + ';\n';
    }
    const args = [];
    const variables = block.getVarModels();
    for (let i = 0; i < variables.length; i++) {
        args[i] = generator.getVariableName(variables[i].getId());
    }
    let code =
        'async function ' +
        funcName +
        '(' +
        args.join(', ') +
        ') {\n' +
        xfix1 +
        loopTrap +
        branch +
        xfix2 +
        returnValue +
        '}';
    code = generator.scrub_(block, code);
    // Add % so as not to collide with helper functions in definitions list.
    // CodeGenerator declaring .definitions protected.
    (generator as any).definitions_['%' + funcName] = code;
    return null;
};

javascriptGenerator.forBlock['procedures_defnoreturn'] = javascriptGenerator.forBlock['procedures_defreturn'];

javascriptGenerator.forBlock['procedures_callreturn'] = function (
    block: Block,
    generator: JavascriptGenerator,
): [string, Order] {
    // Call a procedure with a return value.
    const funcName = generator.getProcedureName(block.getFieldValue('NAME'));
    const args = [];
    const variables = block.getVarModels();
    for (let i = 0; i < variables.length; i++) {
        args[i] = generator.valueToCode(block, 'ARG' + i, Order.NONE) || 'null';
    }
    const code = 'await ' + funcName + '(' + args.join(', ') + ')';
    return [code, Order.FUNCTION_CALL];
};

// Blockly 的 quote_ / multiline_quote_ 不转义 \r，CRLF 文本（粘贴的 CSV 等）会生成非法代码，
// 照源码覆盖一遍，见 utils/textQuoting.ts
installTextQuotingFix(javascriptGenerator);

preSetupCategory('日期与时间', {
    style: 'date_blocks',
    icon: ['日期与时间', CategoryGlyph.date],
    colors: { primary: '#A6A65B', secondary: '#C8C87D', tertiary: '#848448' },
});
// @ts-ignore
await import('./blocks/date');
postSetupCategory();

preSetupCategory('字典', {
    style: 'dict_blocks',
    icon: ['字典', CategoryGlyph.dict],
    colors: { primary: '#5B6EA6' },
});
// @ts-ignore
await import('./blocks/dict');
postSetupCategory();

preSetupCategory('杂项', {
    style: 'my_blocks',
    icon: ['杂项', CategoryGlyph.misc],
    // 只给主色，secondary / tertiary 按规则推导
    colors: { primary: '#0078D7' },
});
// @ts-ignore
await import('./blocks/colour');
// @ts-ignore
await import('./blocks/icon');
addLabel('解析');
// @ts-ignore
await import('./blocks/json');
// @ts-ignore
await import('./blocks/csv');
// @ts-ignore
await import('./blocks/url');
// @ts-ignore
await import('./blocks/type');
postSetupCategory();

preSetupCategory('网络请求', {
    style: 'network_blocks',
    icon: ['网络请求', CategoryGlyph.network],
    colors: { primary: '#0F8A80' },
});
// @ts-ignore
await import('./blocks/network');
postSetupCategory();

preSetupCategory('调试', {
    style: 'debug_blocks',
    icon: ['调试', CategoryGlyph.debug],
    colors: { primary: '#666666', secondary: '#888888', tertiary: '#444444' },
});
// @ts-ignore
await import('./blocks/debug');
postSetupCategory();

toolbox.contents.push({
    kind: 'sep',
});

// 后端送来的分类：使用完整分类元数据（名称 + 图标 + 配色）建立 Blockly 分类
for (const category of window.extraBlocks) {
    preSetupCategory(category.metadata.name, {
        icon: category.metadata.icon,
        colors: category.metadata.colors,
    });

    for (const block of category.blocks) {
        await addV2Block(block);
    }

    if (category.blocks.length == 0) {
        addLabel('滚木分类？');
    }

    postSetupCategory();
}

textMultiline.installBlock({
    javascript: javascriptGenerator,
});
Blockly.setLocale(blocklyLangZhHans);
Blockly.ContextMenuItems.registerCommentOptions();

let projectUuid = new URLSearchParams(location.search).get('id') || '';
if (projectUuid === '') {
    location.href = `/?id=${uuid()}`;
}

const prettierOptions = {
    semi: true,
    singleQuote: true,
    trailingComma: 'all' as const,
    parser: 'babel' as const,
    plugins: [prettierEstreePlugin, prettierBabelPlugin],
};

/**
 * 生成代码（存盘和后端运行共用同一份）
 * @param workspace 工作区实例
 */
export const generateCode = async (workspace: Blockly.Workspace = window.workspace) => {
    let code = javascriptGenerator.workspaceToCode(workspace);
    code = `(async () => {\n${code}\n})();\n`;
    return await prettier.format(code, prettierOptions);
};

/**
 * 运行代码：跑在后端 Jint 上，和自动化真正执行的是同一套运行时，但不落盘
 * @param workspace 工作区实例
 */
export const runCode = async (workspace: Blockly.Workspace = window.workspace) => {
    const code = await generateCode(workspace);
    console.log(code);

    // 只是「开始运行」的回包，运行日志和结果由后端推送（见 onServerPush）
    await wsWaitMessage(ws, { type: 'run', code });
};
window.runCode = runCode;

/**
 * 停止当前正在跑的脚本
 */
export const stopRun = async () => {
    await wsWaitMessage(ws, { type: 'stopRun' });
};
window.stopRun = stopRun;
window.saiOnServerPush = onServerPush;

/**
 * 保存代码
 * @param workspace 工作区实例
 */
export const saveCode = async (workspace: Blockly.Workspace = window.workspace) => {
    const code = await generateCode(workspace);
    console.log(code);

    await wsWaitMessage(ws, {
        type: 'save',
        data: {
            type: 'blocklyAction',
            guid: projectUuid,
            workspace: JSON.stringify(Blockly.serialization.workspaces.save(workspace)),
            code: code,
        },
    });
};
window.saveCode = saveCode;

/** 项目信息（来自后端 load 回包） */
export interface EditorProject {
    /** 项目 id（就是 URL 里的 id） */
    id: string;
    /** 后端回传的项目名，拿不到时为空串 */
    name: string;
}

/** Blockly 注入后的句柄，外壳 UI 通过它驱动编辑器 */
export interface EditorHandle {
    workspace: Blockly.WorkspaceSvg;
    backpack: Backpack;
    project: EditorProject;
    /** 自上次保存/载入之后工作区是否有改动（滚动、缩放、选中这类 UI 事件不算） */
    isDirty(): boolean;
    /** 保存成功后调用，清掉改动标记 */
    markClean(): void;
}

/**
 * 注入 blockly
 *
 * 只有外壳相关的东西在这里配置：透明背景（由 React 卡片负责）、自定义垂直
 * flyout（内边距/间距按设计稿）、关掉自带缩放控件（改用右下角的 React 按钮）。
 * 积木本身仍然由 Blockly 原生渲染。
 *
 * @param dom 要注入的 dom 元素
 */
export const injectBlockly = async (dom: HTMLElement): Promise<EditorHandle> => {
    const workspace = Blockly.inject(dom, {
        toolbox,
        // 缩放按钮由 React 外壳提供（设计稿是右下角三个 40px 圆形按钮）
        zoom: { controls: false },
        // 设计稿右下角只有缩放按钮，没有垃圾桶（删除走右键菜单 / 拖回积木栏）
        trashcan: false,
        // 设计稿里没有滚动条，但 Blockly 在 scrollbars=false 时会把 wheel/drag 一起关掉，
        // 所以这里保留 scrollbars（滚动条本体由 CSS 隐藏），平移靠拖拽/滚轮
        move: { scrollbars: true, drag: true, wheel: true },
        media: './media/',
        theme: createBlocklyTheme(resolveThemeMode()),
        // 换成只改间距的垂直 flyout（16px 内边距、积木间距 16/8）
        plugins: { flyoutsVerticalToolbox: SAI_VERTICAL_FLYOUT },
    }) as Blockly.WorkspaceSvg;

    // 背包内容存在 localStorage 里，不写进项目存档
    const backpack = installBackpack(workspace);
    workspace.addChangeListener(shadowBlockConversionChangeListener);

    window.workspace = workspace;
    Reflect.set(window, 'javascriptGenerator', javascriptGenerator);
    Reflect.set(window, 'Blockly', Blockly);

    let project: EditorProject = { id: projectUuid, name: '' };
    try {
        const data = await wsWaitMessage<{ workspace: string; guid: string; name?: string }>(ws, {
            type: 'load',
            guid: projectUuid,
        });

        project = { id: data.guid, name: data.name ?? '' };
        if (data.guid !== projectUuid) {
            location.href = '/?id=' + data.guid;
        }

        Blockly.Events.disable();
        Blockly.serialization.workspaces.load(JSON.parse(data.workspace), workspace, undefined);
        Blockly.Events.enable();
    } catch (error) {
        console.error('Load Failed!', error);
    }

    // 存档载入完成之后才开始记改动，载入本身的事件不会被算进去。
    // UI 事件（滚动、缩放、选中、气泡等）不算改动，其余一律算。
    let dirty = false;
    workspace.addChangeListener(event => {
        if (dirty) return;
        if ((event as { isUiEvent?: boolean }).isUiEvent) return;
        dirty = true;
    });

    return {
        workspace,
        backpack,
        project,
        isDirty: () => dirty,
        markClean: () => {
            dirty = false;
        },
    };
};

// @ts-ignore
export { Blockly };
// @ts-ignore
// nothing
