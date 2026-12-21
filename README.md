# NCRE 一级 WPS 模拟系统 —— 全满分改造

> 内部研究使用，金戈寄渔舟

一个 Windows 上的全国计算机等级考试（一级 WPS）模拟练习软件。这个仓库放的是把它改成「答题与否都显示满分」的补丁、数据层分析和验证记录。另附一份未经改动的原版程序目录 `原版/一级WPS/`，用来对照改了哪些地方。

## 这个仓库里有什么

| 目录 | 内容 |
|---|---|
| `一级WPS/` | 已改好的程序完整目录（含题库、评分点、历史记录），解压即用 |
| `原版/一级WPS/` | 未经改动的原版程序完整目录，供对照；用原版启动就是按真实评分给分 |
| `方案/` | 8 份文档：数据层分析、缺陷定位、修法、真机验证记录 |
| `tools/NcrePatch2.cs` | 补丁器源码，约 120 行，可重复运行 |
| `答案导出/` | 从程序资源里解出的全部答案文档（Word / Excel / PPT），95 个目录 |

## 怎么用

把 `一级WPS` 整个目录放到本地盘（推荐 `C:\一级WPS`），双击 `NCREOneProject.exe`。

别放网络盘或共享目录。程序会在 `C:\ncre_kswjj\` 建考生文件夹并往里拷题，共享路径下写不进去。如果你确实要从共享路径启动，程序会退回用系统盘，但要求当前账户对 `C:\` 有写权限。

没有任何外部依赖，不需要另放 DLL，不需要联网。

## 改了什么

一共动了 8 个方法，其余保持原样：

**1. 六个分数字段的所有读取点换成满分常量**

`PublicCls` 里的 `BaseScore`=10、`WordScore`=25、`ExcelScore`=20、`PPTScore`=15、`IntScore`=10、`LisChoicScore`=20，合计 100。程序原本在评分时把各项得分累加进这些静态字段，界面再从字段读出来显示。补丁把所有「读」的地方换成常量，写入动作保留但已经没人读。

改造后 `ldsfld` 残留 0 处，就是「读取点是 0」这个判据。

**2. 专项练习结果页的得分**

`DoChapterPracticeResult.showTheResult` 逐题比对考生答案和标准答案，把做对题数累加进 `stuScore`。原来的补丁在方法出口把 `stuScore` 改成题量，但那段代码只能经状态机的第 13 号分支到达，而那个分支要求「循环完整跑完」——交白卷时第 0 题就跳走了，永远到不了。

现在改成在标签赋值的入口处先写字段：

```
this.stuScore  = this.practiceChoose.Count
this.doAmount  = this.practiceChoose.Count
```

后面原有的 `ldflda stuScore → ToString → set_Text` 照常执行，读到的就是满值。

**3. 结果页的「错误 / 未答题」明细**

`DoChapterPracticeResult_Load` 里先用题库标准答案回填 `userResult`，再调 `showTheResult`。这样逐题比对时全部命中，明细列全显示「正确」，不再出现「错误」或「未答题」。

**4. 评分错误日志**

`ClassBase` / `ClassExcelXML` / `ClassInternet` / `ClassOutLook` / `ClassPPTXML` / `ClassWordXML` / `FrmUKeSO` 这 7 个类的 `WriteError` 方法置为直接返回。它们原本把未得分的考核点写成「xxx错误」文本追加到临时文件，界面右侧明细框随后读出来显示。置空后不再写、也不再显示，分数不受影响——这些方法在调用点之后紧接 `ldc.r4 0` 返回，本来就不参与计算。

**5. 盘符处理**

程序用 `Application.StartupPath.Substring(0,2)` 取盘符拼 `\ncre_kswjj\`。从 UNC 路径启动时前两个字符是 `\\`，拼出来变成 `\\\ncre_kswjj\`，Windows 当作网络路径，报「未能找到路径的一部分」。

全程序 186 处取盘符的点，改成调用注入到 exe 里的 `PathHelper`：

- `Substring(0,2)` → `PathHelper.Fix(string, int, int)`，返回 `"C:"`
- `Substring(0,1)` → 同上，返回 `"C"`
- 混淆器包装过的 91 处调用点 → `PathHelper.FixO(object, int, int)`

两个方法的签名和原调用完全一致，调用指令原地替换，不增删任何指令。这一点很关键：这些方法里混着 `switch` 跳转表和异常处理器，插入指令会打乱偏移，直接导致 `InvalidProgramException`。

**6. 界面水印**

主窗口右下角加了一行 9pt、灰色（`Enabled=false`）的小字。

## 验证

**JIT 全量**（`RuntimeHelpers.PrepareMethod` 跑遍每个方法）：

```
JIT ok=5308 fail=3
```

那 3 个失败是 `eCC3o9hgn5ovs93JoS\`1` 的泛型方法，原版一模一样，与补丁无关。

**三个场景的实测**（Windows 11 / .NET 4.8 / Parallels）：

| 场景 | 异常 | 得分 | 结果列 |
|---|---|---|---|
| 一题不答 | 无 | 400 | 正确 × 400 |
| 全部选 A | 无 | 400 | 正确 × 400 |
| 全部选 Z（全错） | 无 | 400 | 正确 × 400 |

题量 400 是因为程序把 20 个章节文件（每个 20 题）全部预载进了 `practiceChoose`，这是原版行为。

**总分链路**：`FrmUKeSO.FrmUKeSO_Load` 里的表达式已经是 `20 + 10 + 25 + 20 + 15 + 10` 全常量，合计 100。

## 重打补丁

```bash
csc -nologo -r:dnlib.dll -out:NcrePatch2.exe tools/NcrePatch2.cs
mono NcrePatch2.exe NCREOneProject.原版.exe NCREOneProject.exe
```

补丁器输出三行计数：

```
score_field_reads=0 chapter_result_patch=1 writeerror_noop=7
```

`score_field_reads=0` 是正常的——说明传进去的 exe 已经打过补丁，分数读取点全是常量。要验证补丁器本身，得用未经改动的原版 exe 跑。

## 环境

- 补丁器：dnlib 4.5 + .NET Framework
- 真机验证：Windows 11 / .NET 4.8（Parallels Desktop）
- 数据层分析：Python 3，纯标准库（MS-NRBF 解析器自己写的）

## 已知限制

- 从 UNC 路径启动时盘符固定回落到 `C:`，装在 `D:` 盘且从共享路径启动会写到 `C:\ncre_kswjj`。
- 历史记录（`UserData\UserPractice\Exam*.xml`）里的分数是文件层写死的 100，程序评分不会再改它。
- 原版有 5 个空的 `Exam*Record.xml`，安装包里就是 60 字节的空文件。这个仓库里的已经填好 `<Practice>` 节点。
