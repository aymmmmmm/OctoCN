using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Diagnostics;

internal sealed partial class Hub {
    internal static readonly string[] Titles={"登录游戏","汉化管理","设置","使用说明"};
    internal static readonly string[] Fonts={"优先用我的中文字体","按需替换西文字体","使用内置中文字体","不改动字体"};
    internal static readonly string[] FontHints={
        "有自定义中文字体就优先沿用。没有时用内置字体。",
        "想少改字体时选。只替换确认不支持中文的内置字体。",
        "想用游戏自带的中文字体时选。已有外置字体仍优先。",
        "已自行配好全部字体时选。缺字或方框不会自动修复。"
    };
    internal static readonly string[] Sources={"自动查找战网版魔兽","手动选择战网版魔兽目录"};
    internal static readonly string[] SourceHints={
        "先选这个。找不到战网版魔兽也能安装，图片沿用原版。",
        "自动查找失败时选。指定含 Data 的战网版魔兽根目录。"
    };
}
