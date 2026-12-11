# 圣所可视化 · Sanctuary Visual

Monster Sanctuary（怪物圣所）可视化 Mod 编辑器　作者：**y1jiao**

一个给《Monster Sanctuary（怪物圣所）》用的可视化 Mod 工具：不用写代码，点几下就能改技能树、必杀技、光暗转化和基础数值，还能一键把所有怪物随机打乱。

> 仅供个人学习和单机娱乐使用，请支持正版。

---

## 它能做什么

- **怪物数值**：攻击 / 魔力 / 防御 / 生命 / 法力，按倍数或固定值改，带实时预览
- **技能 / 被动**：直接改技能预制体上的组件字段（伤害倍率、耗蓝、触发概率……）
- **技能树**：图形化看每只怪的 4~5 棵树，点任意格子换成别的技能，换过的打紫色「换」标记
- **必杀技**：每只怪 3 个必杀技，可单独替换（只能换必杀技，换成普通技能游戏里放不出来）
- **光 / 暗转化**：改转化时获得的被动
- **🎲 随机打乱全部**：一次把所有怪物洗一遍，支持指定随机种子复现
- **中英双语**：右上角一键切换，选择会记住

### 随机打乱的规则

不是无脑乱塞，有几条硬约束：

1. **每棵技能树必须保留一条完整的攻击线**（同名技能 1→5 级，如「酸雨 → 酸雨2 → … → 酸雨5」）。
   原因：游戏里要靠攻击技能才能把技能树往下推层，一条攻击线都没有的树，玩家点不动、等于废了。
2. **允许一棵树有多条完整线**，线的类型不限（攻击 / 治疗 / 增益都行）。
3. **除了这些完整线，其余格子只放被动技能**，不允许出现零散的攻击技能，否则树会变成一锅粥。

---

仓库地址：https://github.com/y1jiao/Sanctuary_Visual

## 环境要求

- Windows
- .NET Framework 4.x（系统自带）
- 一份正版《Monster Sanctuary》（Steam）

## 构建

工具需要从你自己的游戏里导出数据，**仓库里不包含任何游戏素材**（技能表、图标、立绘、本地化文本都不含），请自行生成。

```
# 1) 准备依赖（不随仓库分发）
_tools/roslyn/tools/csc.exe          # Roslyn 编译器，可从 NuGet 包 Microsoft.Net.Compilers 取
_tools/bepinex/BepInEx/core/Mono.Cecil.dll   # 可从 BepInEx 或 NuGet 取

# 2) 改 tools/build.py 顶部的 GAME 路径，指向你的游戏目录

# 3) 导出数据（需要游戏能正常启动）
SanctuaryVisual.exe --dump <游戏目录>

# 4) 生成技能表 / 图集
python tools/extract_l10n.py
python tools/gen_components.py
python tools/gen_skilltree.py

# 5) 编译
python tools/build.py
```

产物：
- `out/MSModKit.dll` —— 注入进游戏的运行时
- `SanctuaryVisual.exe` —— 单文件 GUI（内嵌运行时和数据）

## 使用

1. 打开 exe，选游戏目录
2. 点「安装 / 修复」注入一次（会备份原文件）
3. 改你想改的，点「保存并生效」
4. 进游戏

「卸载恢复原版」会把游戏文件还原，并清空所有修改规则。

命令行也能用：

```
SanctuaryVisual.exe --install   <游戏目录>
SanctuaryVisual.exe --uninstall <游戏目录>
SanctuaryVisual.exe --randomize <游戏目录> [种子] [trees,ults,stats]
SanctuaryVisual.exe --selftest
```

## 目录结构

```
src/
  Tool.cs        程序入口、规则文件的读写、安装/卸载、自检
  MainForm.cs    界面
  SkillTree.cs   技能树数据模型、画布、技能选择器
  Randomizer.cs  随机打乱（含「完整攻击线」约束）
  Runtime.cs     注入游戏的运行时：换技能 / 必杀技 / 转化 / 数值
  Dump.cs        从游戏里导出技能树、图标、立绘
  Patcher.cs     用 Mono.Cecil 把钩子打进 Assembly-CSharp
tools/           数据生成与构建脚本
```

## 实现要点

- 游戏里每只怪的技能树是 `SkillTree` 组件，但**有两套并列数据**：`TierNSkills`（GameObject 列表）和 `TierNSkillEntries`（存 `BaseSkill` 组件）。界面渲染走后者，两套都得改。
- 树的身份不能只用「第 1 层第一个技能名」——好几只怪共用同一个起手技能，但后面几层完全不同。所以用整棵树 5 层内容的 FNV 指纹来唯一定位。
- 必杀技在 `SkillManager.Ultimates`，光暗转化在 `SkillManager.LightSkill` / `DarkSkill`，都不在技能树里，需要单独登记进技能索引。
- 换技能规则可能上万条，运行时按指纹分桶索引，否则每棵树都要遍历全部规则。

## 署名

- 作者：**y1jiao**
- 代码由 **WorkBuddy AI** 协助完成

## 许可

代码可自由参考、修改。游戏素材版权归 Moi Rai Games 所有，本项目不包含也不分发。
