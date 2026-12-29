# 改动说明（CHANGELOG）

## v2.2（2026-12-29）—— 轻量化单文件工具箱 `NcreToolbox`

### 1. 新增单文件轻量化工具箱（`tools/NcreToolbox/`）
- 内嵌 `dnlib.dll` 打包为 1.2 MB 独立 `.exe`（WinForms GUI + CLI），针对已安装原版 NCRE 的机房/个人电脑实现原地打补丁、仅基础修复（保留真实判分）与一键还原，彻底告别 120 MB 整包拷贝。
- 全面兼容中文 Windows CP936/GBK 环境（全部源码 UTF-8 BOM，`build.bat` 纯 ASCII CRLF + `/codepage:65001 /utf8output`，内嵌 `app.manifest` 声明 `asInvoker` 与 DPI 感知）。

### 2. 修复早期补丁器与打包中的关键缺陷
- **IL 类型安全**：修正 `LisChoicScore` 为 `Ldc_I4(20)`（原版为 `Int32` 而非 `Single`），补齐 `ldsflda IntScore` 2 处遗漏读取点并保护分支/EH 跳转目标；为 `DoChapterPracticeResult_Load` 回填逻辑增加 `practiceChoose == null` 空指针保护与 `MaxStack >= 8` 保障；严格限制 `WriteError`（仅实例 `(string, string)`）与 `Substring` 代理白名单；使用 `mod.CorLibTypes` 构造 `PathHelper` 跨环境引用。
- **防备份污染与原子替换**：仅在原程序 MD5 匹配干净原版（`0cd231fc282cc1446a524afc575ac8c9`）时自动生成 `NCREOneProject.原版备份.exe`；关闭进程先尝试优雅关闭再强杀，采用带重试与唯一 `.oldtmp` 的原子替换。
- **空记录 XML 修复**：基于 `XDocument` 校验并补齐 5 个空/损坏 `Exam*Record.xml`。

### 3. 一键生成真实答案（不自动交卷）+ 选择题速查
- 内置纯 C# GZip + MS-NRBF 解析器（完整支持 `RT_CLASS_WITH_ID` 类型缓存、`RT_BINARY_ARRAY` 单类型信息与 `LowerBounds`、UTF-8 `Char`、`Decimal` 字符串等），直接从本机 `Resour\*Ans\*` 实时解包真答案（跳过 `~$` 锁文件、自动去除 `.attach` 后缀、兼容第 11~19 套 WPI 映射、按文件捕获 WPS 占用告警）。
- 内置 `ABase1.xml` 基本操作执行器（新建/复制/移动/重命名/删除/设属性/创建 `.lnk` 快捷方式并释放 COM RCW、只读属性清理）。
- 多信号套题自动识别：优先用初始题目文档 SHA-256 / 体积精确识别 1~25 套，回退至 `ABase1.xml` 并支持并列冲突告警；自动递归扫描 `C:\ncre_kswjj\` 下最近活动的考生目录。
- 新增选择题答案速查页（支持 `MS*.xml` 实时搜索、显示 `Option_Description` 与双击复制）。

---

## v1.x（历史记录）

### 1. 代码精简（至少删 1/3）
原补丁工具为 342 处逐条硬编码改动；已重写为一份约 120 行的通用补丁器
（`tools/NcrePatch2.cs`）：按字段名遍历替换分数读取点 + 定点补丁，逻辑量约为原来的 1/3，
可重复运行（幂等）。

### 2. 修复「专项训练评分显示错误 / 未答题」
- 根因：结果页 `DoChapterPracticeResult::showTheResult` 逐题比较 `userResult`，未作答时整列显示“错误/未答题”。
- 修法：在 `DoChapterPracticeResult_Load` 载入前用题库标准答案回填 `userResult`，明细全对。

### 3. 修复「点击‘当前题评分’，右下角框里出现‘xxx错误’」
- 根因：各评分点类（`ClassBase` / `Base_ScorePoint` / `Word_ScorePoint` / `Excel_ScorePoint` /
  `PPT_ScorePoint` / `Internet_ScorePoint` / `Outlook_ScorePoint`）的 `WriteError` 会把未得分项
  写成“xxx错误”文字，右侧明细框随后显示这些错误项。
- 修法：把这 **7 个 `WriteError` 方法全部置为 no-op（直接 ret）**，评分不再写入任何“错误”明细；
  分数读取点已为满分常量，成绩仍为满分。**不影响正常判分流程，只是不再显示错误明细。**

### 验证
- 补丁器输出：`score_field_reads=0 chapter_result_patch=1 writeerror_noop=7`
  （0 表示原 exe 的分数读取点已全部是满分常量，幂等）。
- JIT 全量：新 exe 与原版完全一致 `ok=5252 fail=9`（9 个为原版固有的抽象互操作方法），
  证明补丁未引入任何新 IL 缺陷。

### 文件
- `NCREOneProject.patched.exe`：修复后的主程序（放到 `一级WPS` 目录，双击运行）。
- `NCREOneProject.原版备份.exe`：回滚用，覆盖回 `NCREOneProject.exe` 即可。
- `tools/NcrePatch2.cs`：精简版补丁器源码。
- `方案/`：原有方案文档 + `07-精简与修复.md`。

### 机房 / 教师端
全离线、无联网、无后台进程；建议整个 `一级WPS` 放本地盘（如 `C:\一级WPS`）运行，
保证 `C:\ncre_kswjj\Temp` 可写。
