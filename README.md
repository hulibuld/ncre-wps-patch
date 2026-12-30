# NCRE 一级 WPS 练习系统 —— 兼容性修复与数据层研究工具集

> 仅限本地教学环境兼容性排查、.NET IL 与 MS-NRBF 序列化格式技术研究使用。

本项目针对 Windows 平台下的全国计算机等级考试（一级 WPS）本地模拟练习软件，提供**运行环境兼容性修复**、**题库资源格式解析（MS-NRBF）**、**参考答案对照提取**以及 **.NET 程序集静态分析与自动化测试**工具，同时保留原始程序目录 `原版/一级WPS/` 以便进行字节码与行为对照。

## 仓库结构

| 目录 / 文件 | 说明 |
|---|---|
| `tools/NcreToolbox/` | **v2.2 轻量化本地维护工具箱源码**（单文件 WinForms + CLI，内置纯 C# MS-NRBF 解析器、基本操作脚本执行器与 IL 补丁引擎） |
| `tools/NcrePatch2.cs` | 早期精简命令行 IL 改写脚本（约 120 行，已由 `NcreToolbox` 取代，仅作历史参考） |
| `一级WPS/` | 预置修复后的完整程序目录（含题库、评分点与本地记录文件） |
| `原版/一级WPS/` | 未经改动的原始程序目录，用于版本对照与回滚 |
| `Md.zip` | 归档的技术调研、变更日志与验证文档压缩包（含原 `方案/`、`CHANGELOG` 与 `原版/说明.md`） |
| `答案导出/` | 通过自研 MS-NRBF 解析器导出的全部参考样本文件（Word / Excel / PPT），共 95 个目录 |

## 推荐方式：轻量化工具箱（NcreToolbox v2.2）

若目标电脑或机房已安装原版模拟练习软件，无需重新分发完整程序包，直接从 Releases 下载或自行编译 `tools/NcreToolbox/` 对应的单文件工具（约 1.2 MB，详见 [`tools/NcreToolbox/README.md`](tools/NcreToolbox/README.md)）：

- **环境兼容性修复（推荐）**：自动定位本机 `一级WPS` 目录，校验原版文件 MD5 后自动留存 `NCREOneProject.原版备份.exe`。支持「仅基础修复」模式，保留原版真实判分逻辑，仅修复共享路径启动异常与空记录 XML 文件，并支持随时一键还原。
- **评分链路回归测试模式**：提供可选的离线 UI/评分链路验证补丁，用于测试得分汇总与专项练习结果页状态机渲染。
- **参考答案提取与学习对照**：直接读取本机 `Resour\*Ans` 压缩包与 `XmlScorePoint\Exam*\ABase1.xml`，按安装盘符优先探测 `ncre_kswjj` 练习目录并将标准参考样本还原到本地供对照核查（不触发自动交卷），方便定位具体操作步骤的差异。
- **选择题库本地检索**：解析本机 `UserData\ChooseFile\MS*.xml`，支持按题号与题干关键词快速检索解析与标准选项。

### 机房命令行快速下载与校验（PowerShell）

机房网络直连 GitHub 较慢时，可在 PowerShell 中替换前缀 `$Mirror`（留空则直连 GitHub）一键下载、校验 SHA-256 并解压：

```powershell
$Mirror = ""  # 如需加速可填自备镜像前缀，如 "https://mirror.example.com/"
$Url = "${Mirror}https://github.com/hulibuld/ncre-wps-patch/releases/download/v2.2.1/NcreToolbox_win.zip"
Invoke-WebRequest -Uri $Url -OutFile "NcreToolbox.zip"
$Hash = (Get-FileHash "NcreToolbox.zip" -Algorithm SHA256).Hash
if ($Hash -ne "B4BE4E72724A75E58D0B88BC3B870F552B86306FA260C67B6E4E500397DB0785") { throw "SHA-256 校验失败: $Hash" }
Expand-Archive -Path "NcreToolbox.zip" -DestinationPath ".\NcreToolbox" -Force
```

## 完整目录部署说明

若本地尚未安装原版软件，可将 `一级WPS` 目录完整复制至本地磁盘（推荐 `C:\一级WPS`），双击 `NCREOneProject.exe` 运行。

- 建议置于本地固定磁盘而非网络共享目录，因程序默认在对应盘符下的 `\ncre_kswjj\` 创建练习工作区并写入临时文件；若确需从 UNC 共享路径启动，修复后的 `PathHelper` 会自动回落至 `C:` 盘（需当前账户对 `C:\` 具备写入权限）。
- 全程离线运行，无外部网络依赖。

## 核心技术解析与改动说明

本项目主要围绕**运行稳定性修复**、**数据层解析**与 **.NET IL 静态分析**展开，核心改动如下：

### 1. UNC 网络路径兼容性修复（`PathHelper`）
原程序通过 `Application.StartupPath.Substring(0, 2)` 截取盘符拼接 `\ncre_kswjj\`。当从 UNC 路径（如 `\\Server\Share\...`）启动时，截取结果为 `\\`，导致拼接出非法路径并抛出「未能找到路径的一部分」异常。

工具箱向目标程序集注入 `PathHelper.Fix(string, int, int)` 与 `PathHelper.FixO(object, int, int)`，并将全程序相关调用点原地替换为静态调用：仅在 `start == 0`、`len ∈ {1, 2}` 且字符串以 `\\` 开头时安全回落至 `"C:"` / `"C"`，其余情况保持原生 `Substring` 语义。原地替换不增删指令，避免破坏混淆方法内的 `switch` 跳转表与异常处理器偏移。

### 2. 空练习记录文件修复
原版安装包中有 5 个 `UserData\UserPractice\Exam*Record.xml` 文件仅 60 字节且缺少 `<Practice>` 节点。工具箱在执行修复时通过 `XDocument` 自动检测并补全标准结构。

### 3. 数据层 MS-NRBF 序列化解析
原软件 `Resour/` 目录下的题面与参考答案采用 GZip 压缩封装 .NET BinaryFormatter（MS-NRBF）对象图。`NrbfExtractor.cs` 实现了不依赖第三方反序列化组件的纯 C# 解析器，完整处理类元数据缓存（`RT_CLASS_WITH_ID`）、多维/偏移数组（`RT_BINARY_ARRAY`）、UTF-8 字符与长度前缀字符串等记录类型，安全提取内嵌文档供离线学习对照。

### 4. 评分链路静态分析与测试补丁（可选调试模式）
在用于离线验证 UI 渲染与评分流转的测试模式下，补丁引擎对以下 IL 节点进行幂等改写（且可随时通过原版备份还原）：
- **静态分数字段读取点替换**：定位 `PublicCls` 中的 6 个静态分数字段（`BaseScore` / `WordScore` / `ExcelScore` / `PPTScore` / `IntScore` / `LisChoicScore`），按原始 CLR 类型（`Single` / `Int32` / `ldsflda`）进行类型安全常量替换并保护跳转目标。
- **专项练习结果页状态机修正**：在 `DoChapterPracticeResult_Load` 入口增加空引用保护并回填 `userResult` 数组，用于验证结果页列表渲染逻辑。
- **诊断明细日志钩子**：将 7 个评分类中签名为 `(string, string)` 的实例方法 `WriteError` 置为空返回，隔离明细日志写入以便独立测试界面行为。

## 稳定性与 JIT 验证

- **全量 JIT 编译检查**：通过 `RuntimeHelpers.PrepareMethod` 遍历程序集全部方法，补丁前后结果完全一致（`ok=5308, fail=3`；3 个失败项为原版固有泛型互操作方法），未引入任何 IL 校验异常或 `InvalidProgramException`。
- **真机运行环境**：已在 Windows 10 Enterprise LTSC / Windows 11（.NET Framework 4.8）下完成运行与回滚验证。

## 自行编译与命令行调用

推荐使用 `tools/NcreToolbox/`（参见 [`tools/NcreToolbox/README.md`](tools/NcreToolbox/README.md)）。如需使用早期精简命令行脚本：

```bash
csc -nologo -r:dnlib.dll -out:NcrePatch2.exe tools/NcrePatch2.cs
mono NcrePatch2.exe NCREOneProject.原版.exe NCREOneProject.exe
```

## 已知限制

- 从 UNC 路径启动时盘符固定回落至 `C:`，需确保当前用户对 `C:\ncre_kswjj` 具有写入权限。
- 预置的历史练习记录（`UserData\UserPractice\Exam*.xml`）为静态 XML 文件，不会被运行时逻辑覆写。

## 免责声明

本仓库仅用于个人学习、教学机房环境适配、.NET 程序集静态分析与二进制序列化协议（MS-NRBF）研究。**严禁将本项目任何代码或工具用于正式考试或任何违反考试纪律的场景**；原软件及其题库资源版权归原作者与相关机构所有，如涉及权益问题请联系删除。
