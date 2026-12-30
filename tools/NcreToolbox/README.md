# NcreToolbox v2.2（轻量化本地维护与学习辅助工具箱）

面向已安装 NCRE 一级 WPS 模拟练习软件的 Windows 电脑与教学机房，将原本 120 MB 的整包分发压缩为 **1.2 MB 单文件 `.exe`**（内嵌 `dnlib.dll`，零外部依赖，免安装，支持 GUI 与命令行）。

## 核心功能

1. **环境修复与版本管理（Tab 1）**
   - **仅基础修复（推荐，保留真实判分）**：自动校验原版程序 MD5（`0cd231fc282cc1446a524afc575ac8c9`）并生成 `NCREOneProject.原版备份.exe`（防备份污染），以内存字节流加载并释放 `ModuleDefMD` 避免无备份时的文件句柄锁定；仅注入 UNC 共享路径回落修复（`PathHelper`）与 5 个空记录 XML 自动修复，完整保留原版判分逻辑。
   - **评分链路测试补丁（可选调试模式）**：对静态分数字段读取点、专项练习结果页与诊断日志钩子执行类型安全且幂等的 IL 改写，用于离线验证界面渲染与汇总链路。
   - **一键还原原版**：随时从 `NCREOneProject.原版备份.exe` 原子替换回原始程序。
2. **标准参考答案提取与对照（Tab 2）**
   - 内置纯 C# GZip + MS-NRBF 解析器与 `ABase1.xml` 文件操作执行器（支持 Windows 仅修改大小写的安全两步重命名与异常回滚），直接从本机 `Resour\*Ans\*` 与 `XmlScorePoint\Exam*\ABase1.xml` 提取标准参考样本至本地练习目录（按 NCRE 安装盘符优先探测 `\ncre_kswjj\` 下最近活动的子目录）。
   - 多信号自动识别当前练习套题（按体积初筛 + 内存指纹缓存加速 SHA-256 精确匹配，覆盖全部 1~25 套；回退至 `ABase1.xml` 并在多套冲突时提示核对）。
   - 支持按模块勾选（基本操作 / WPS文字 / WPS表格 / WPS演示 / 上网邮件），提取后**不触发自动交卷**，便于在真实判分模式下逐项对照和自查修改。
3. **选择题库本地检索（Tab 3）**
   - 自动读取本机 `UserData\ChooseFile\MS*.xml`，支持按题号/题干实时搜索，查看选项解析并双击复制参考选项。

## 命令行用法

```bat
NcreToolbox.exe --patch-fixonly "C:\一级WPS"
NcreToolbox.exe --patch "C:\一级WPS"
NcreToolbox.exe --restore "C:\一级WPS"
NcreToolbox.exe --detect "C:\一级WPS"
NcreToolbox.exe --fill "C:\一级WPS" 1
```

## 自行编译（Windows .NET 4.x）

将 `dnlib.dll`（`net45` 版本）放在本目录下，运行：

```bat
build.bat
```

## 免责声明

本工具仅用于教学机房环境兼容性修复、离线学习对照与 .NET 技术研究，请勿用于任何正式考试或违规场景。
