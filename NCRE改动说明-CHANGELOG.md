# 改动说明（CHANGELOG）

## v2.2（2026-12-29）—— 轻量化本地维护工具箱 `NcreToolbox`

### 1. 新增单文件轻量化维护工具（`tools/NcreToolbox/`）
- 内嵌 `dnlib.dll` 编译为 1.2 MB 独立 `.exe`（WinForms GUI + CLI），针对已安装原版 NCRE 练习软件的机房与个人电脑实现原地兼容性修复、版本备份与一键还原，避免 120 MB 整包重复分发。
- 适配中文 Windows CP936/GBK 编译与运行环境（源码统一 UTF-8 BOM，`build.bat` 纯 ASCII CRLF + `/codepage:65001 /utf8output`，内嵌 `app.manifest` 声明 `asInvoker` 与 DPI 感知）。

### 2. 修复早期脚本与打包中的技术缺陷
- **IL 类型安全修正**：修正 `LisChoicScore` 字段为 `Ldc_I4(20)`（原版为 `Int32` 而非 `Single`），补齐 `ldsflda IntScore` 2 处读取点并保护分支/异常处理器跳转目标；为 `DoChapterPracticeResult_Load` 入口增加 `practiceChoose == null` 空引用保护与 `MaxStack >= 8` 保障；严格校验 `WriteError`（实例 `(string, string)` 签名）与 `Substring` 代理白名单；使用 `mod.CorLibTypes` 构造 `PathHelper` 跨环境引用。
- **防备份污染与原子替换**：仅在原程序 MD5 匹配干净原版（`0cd231fc282cc1446a524afc575ac8c9`）时自动留存 `NCREOneProject.原版备份.exe`；关闭运行进程先尝试优雅退出再终止，采用带重试与唯一 `.oldtmp` 的原子替换。
- **空记录 XML 修复**：基于 `XDocument` 校验并补齐 5 个空/损坏 `Exam*Record.xml`。

### 3. MS-NRBF 数据层解析与参考样本提取
- 内置纯 C# GZip + MS-NRBF 解析器（完整支持 `RT_CLASS_WITH_ID` 类型缓存、`RT_BINARY_ARRAY` 单类型信息与 `LowerBounds`、UTF-8 `Char`、`Decimal` 字符串等），直接从本机 `Resour\*Ans\*` 实时提取参考样本（跳过 `~$` 锁文件、自动去除 `.attach` 后缀、兼容第 11~19 套 WPI 映射、按文件捕获 WPS 占用告警）。
- 内置 `ABase1.xml` 基本操作执行器（新建/复制/移动/重命名/删除/设属性/创建 `.lnk` 快捷方式并释放 COM RCW、只读属性清理），支持多信号套题自动识别（SHA-256 / 体积 / `ABase1.xml` 并列告警）与 `C:\ncre_kswjj\` 最近活动目录探测。
- 新增本地选择题库检索页（支持 `MS*.xml` 实时搜索、显示 `Option_Description` 与双击复制）。

## v1.x（历史记录）

### 1. 补丁脚本重构与精简
将早期 342 处硬编码改写逻辑重构为约 120 行的通用 IL 改写脚本（`tools/NcrePatch2.cs`）：按字段名遍历替换静态分数字段读取点与定点状态机补丁，逻辑量精简至约 1/3，且支持幂等重复运行。

### 2. 专项练习结果页状态机渲染修复
- 根因：结果页 `DoChapterPracticeResult::showTheResult` 逐题比对 `userResult`，未初始化时列表渲染状态异常。
- 修法：在 `DoChapterPracticeResult_Load` 入口增加标准数组初始化逻辑，验证结果页完整渲染。

### 3. 评分诊断明细钩子隔离
- 根因：7 个评分类（`ClassBase` / `Base_ScorePoint` / `Word_ScorePoint` / `Excel_ScorePoint` / `PPT_ScorePoint` / `Internet_ScorePoint` / `Outlook_ScorePoint`）的 `WriteError` 会向临时明细文件追加错误日志。
- 修法：在测试模式下将上述 7 个 `WriteError` 方法置为空返回（`ret`），隔离明细写入以便独立调试界面展示。

### 验证记录
- 脚本输出：`score_field_reads=0 chapter_result_patch=1 writeerror_noop=7`（幂等验证通过）。
- 全量 JIT 检查：改写前后与原版完全一致（`ok=5252 fail=9`，9 项为原版固有抽象互操作方法），未引入 IL 缺陷。

### 运行环境说明
全离线、无联网、无后台常驻进程；建议将 `一级WPS` 放置于本地磁盘（如 `C:\一级WPS`）运行，并确保 `C:\ncre_kswjj\` 具备写入权限。
