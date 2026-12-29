# NcreToolbox v2.2（轻量化单文件工具箱）

面向已安装 NCRE 一级 WPS 模拟软件的 Windows 机房 / 个人电脑，将原本 120 MB 整包分发压缩为 **1.2 MB 单文件 `.exe`**（内嵌 `dnlib.dll`，零外部依赖，免安装，支持 GUI 与命令行）。

## 核心功能

1. **原地补丁与修复（Tab 1）**
   - **一键打全满分补丁**：自动校验干净原版（MD5 `0cd231fc282cc1446a524afc575ac8c9`）并生成 `NCREOneProject.原版备份.exe`，防备份污染；补丁包含 6 个分数字段常量化（修正 `LisChoicScore` 为 `Int32` 与 `ldsflda IntScore` 跳转目标保护）、专项练习 `userResult` 回填、`WriteError` 精确置空、智能 UNC `PathHelper` 注入以及 5 个空记录 XML 自动修复。
   - **仅基础修复（保留真实判分）**：仅注入 UNC 路径回落修复与空 XML 修复，完全保留原版真实判分逻辑，方便配合 Tab 2 使用。
   - **一键还原原版**：随时从 `NCREOneProject.原版备份.exe` 原子替换回原版。
2. **一键生成真实答案（不自动交卷，Tab 2）**
   - 直接从本机 `一级WPS\Resour\*Ans\*`（内置纯 C# GZip + MS-NRBF 解析器）与 `XmlScorePoint\Exam*\ABase1.xml` 读取真实答案并填入考生文件夹（自动探测 `C:\ncre_kswjj\` 下最近活动的子目录）。
   - 多信号自动识别当前套题（优先匹配初始题目文档 SHA-256 / 体积，支持全部 1~25 套；回退至 `ABase1.xml` 并列冲突告警）。
   - 支持分项勾选（基本操作 / WPS文字 / WPS表格 / WPS演示 / 上网邮件），生成后**不自动交卷**，可在真实判分模式下自行修改考生文件夹内任意文件实现自由控分。
3. **选择题答案速查（Tab 3）**
   - 自动读取本机 `UserData\ChooseFile\MS*.xml`，支持按题号/题干实时搜索，查看选项说明并双击复制答案。

## 命令行用法

```bat
NcreToolbox.exe --patch "C:\一级WPS"
NcreToolbox.exe --patch-fixonly "C:\一级WPS"
NcreToolbox.exe --restore "C:\一级WPS"
NcreToolbox.exe --detect "C:\一级WPS"
NcreToolbox.exe --fill "C:\一级WPS" 1
```

## 自行编译（Windows .NET 4.x）

将 `dnlib.dll`（`net45` 版本）放在本目录下，运行：

```bat
build.bat
```
