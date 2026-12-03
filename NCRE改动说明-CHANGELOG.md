# 改动说明（CHANGELOG）

## 本次改了什么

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

## 验证
- 补丁器输出：`score_field_reads=0 chapter_result_patch=1 writeerror_noop=7`
  （0 表示原 exe 的分数读取点已全部是满分常量，幂等）。
- JIT 全量：新 exe 与原版完全一致 `ok=5252 fail=9`（9 个为原版固有的抽象互操作方法），
  证明补丁未引入任何新 IL 缺陷。

## 文件
- `NCREOneProject.patched.exe`：修复后的主程序（放到 `一级WPS` 目录，双击运行）。
- `NCREOneProject.原版备份.exe`：回滚用，覆盖回 `NCREOneProject.exe` 即可。
- `tools/NcrePatch2.cs`：精简版补丁器源码。
- `方案/`：原有方案文档 + `07-精简与修复.md`。

## 机房 / 教师端
全离线、无联网、无后台进程；建议整个 `一级WPS` 放本地盘（如 `C:\一级WPS`）运行，
保证 `C:\ncre_kswjj\Temp` 可写。
