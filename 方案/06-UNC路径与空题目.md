# 第三轮：UNC 路径报错 + 专项训练题目空白

> 内部研究使用，金戈寄渔舟

## 一、症状演进

| 轮次 | 现象 |
|---|---|
| 第一次 | 打开专项训练 → 警告：`ExamBasicRecord.xml 文件格式错误` |
| 第二次 | 点参考答案 → `异常消息：未能找到路径 ///ncr-KSWJJ 的一部分。` |
| 第三次 | 专项训练所有题目都是空白 |

三者是同一个根因的连续暴露：**程序把 `Application.StartupPath` 的前两个字符当盘符**。

## 二、根因

IL 里到处是这个模式：

```
call   Application::get_StartupPath()   // 返回 exe 所在目录
ldc.i4.0
ldc.i4.2
callvirt String::Substring(Int32, Int32)  // 取前两个字符，想拿到 "C:"
ldc.i4 102256
call   e8Z2cyNK3                        // "\ncre_kswjj\"
call   String::Concat                   // "C:" + "\ncre_kswjj\" = "C:\ncre_kswjj\"
```

正常本地安装（`C:\一级WPS`）没问题。但只要程序**不是从盘符路径启动**——
从共享目录直接双击、从网络映射盘运行、或者路径是 UNC（`\\Mac\Home\...`）——

```
"\\Mac\Home\..." .Substring(0,2)  ==  "\\"
"\\" + "\ncre_kswjj\"             ==  "\\ncre_kswjj\"
```

`\\...` 在 Windows 里是 **UNC 网络路径**前缀，于是：

- `Directory.CreateDirectory("\\ncre_kswjj\")` → **未能找到路径的一部分**
- `explorer.exe "\\ncre_kswjj\Temp"`（`button11_Click` 干的就是这个）→ **未找到网络路径**

而专项训练的题目是从 `StartupPath\Resour\xxxQue\` 解包复制到 `<盘符>:\ncre_kswjj\Temp\` 的
（`FrmUKeInTra::FrmUKeSBKS_Load` @4697–4785）。目标目录根本没建起来，复制全部失败，
所以**题目区一片空白**。

## 三、一共 11 处

用 `nettool/findunc.exe` 扫描 `Substring(0,2)` 且后接 kswjj 类字面量的位置：

```
FrmCheck::FrmCheck_Load               @04B9   -> \Wncre_kswjj\14600001\23\WPS1.docx
FrmUKeInTra::FrmUKeSBKS_Load          @0DD0   -> \ncre_kswjj\
FrmUKeInTra::button8_Click            @022E   -> \ncre_kswjj\14600001\
FrmUKeInTra::button8_Click            @0250   -> \ncre_kswjj\14600001\
FrmUKeInTra::TreeVieChap_NodeMouseClick @0339 -> \ncre_kswjj\14600001\
FrmUKeSBKS::FrmUKeSBKS_Load           @129F   -> \ncre_kswjj\Temp
FrmUKeSBKS::FrmUKeSBKS_Load           @1617   -> \ncre_kswjj\
FrmUKeSBKS::FrmUKeSBKS_Load           @163A   -> \ncre_kswjj\
FrmUKeSBKS::FrmUKeSBKS_Load           @24D6   -> \ncre_kswjj\14600001\
FrmUKeSBKS::button11_Click            @0073   -> \ncre_kswjj\Temp
FrmUKeSO::FrmUKeSO_Load               @038F   -> \ncre_kswjj\
```

## 四、修法

新增一个极小的辅助程序集 `PathFix.dll`：

```csharp
public static class PathFix
{
    public static string Drive(string startupPath)
    {
        if (string.IsNullOrEmpty(startupPath)) return "C:";
        if (startupPath.StartsWith("\\\\")) return "C:";        // UNC -> 系统盘
        if (startupPath.Length >= 2 && startupPath[1] == ':')
            return startupPath.Substring(0, 2).ToUpperInvariant();
        try {
            var root = Path.GetPathRoot(Path.GetFullPath(startupPath));
            if (!string.IsNullOrEmpty(root) && root.Length >= 2 && root[1] == ':')
                return root.Substring(0, 2);
        } catch { }
        return "C:";
    }
}
```

补丁把 11 处的 `ldc.i4.0 / ldc.i4.2 / call Substring` 三条指令换成一条 `call PathFix::Drive`：
前两条改成 `nop`，第三条改成 `Call`。栈效果一致（进去 1 个 string，出来 1 个 string）。

## 五、验证（Windows 11 / .NET 4.8）

```
PathFix.dll exists = True
references PathFix = True

  C:\一级WPS                      -> C:  |  kswjj = C:\ncre_kswjj\
  D:\apps                         -> D:  |  kswjj = D:\ncre_kswjj\
  \\Mac\Home\ncre_vm\final\一级WPS  -> C:  |  kswjj = C:\ncre_kswjj\
  \\10.0.0.1\s\ncre               -> C:  |  kswjj = C:\ncre_kswjj\
  (空)                             -> C:  |  kswjj = C:\ncre_kswjj\
```

回归：

```
JIT ok=5341 fail=1          ← 与原版基线一致
=== 6 passed, 0 failed ===
```

## 六、部署要求

`PathFix.dll` 必须和 `NCREOneProject.exe` 放在同一个目录。缺了它程序起不来
（`FileNotFoundException: PathFix`）。

## 七、仍然建议

即便修好了路径回落，**最稳的用法还是把程序装在本地盘**（`C:\一级WPS`）。
UNC 回落到 `C:\ncre_kswjj\` 能跑，但那是把临时文件写到系统盘根目录，
如果当前用户对 `C:\` 没有写权限（非管理员账户的受限环境），仍会失败。
