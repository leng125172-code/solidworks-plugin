# Solidworks插件

面向机加工工程图的自动标注与排版项目。当前公开代码是 **SOLIDWORKS 2021 SP5.1 离线验证工具**，尚未交付生产插件。请只在专用测试环境中运行。

## 版本路线

- **V1** 自动出图、模板配置、原生尺寸标注和排版，工程师人工复核。无需 OpenCV 或大模型。
- **V2** 增加 OpenCV 渲染结果检查，提示可能的文字遮挡。
- **V3** 按需使用大模型辅助复核，保留人工确认。

## 验证范围

测试程序在空会话中自建带孔板，创建两个视图，添加长、宽、孔径尺寸并移动一个标注，保存工程图和 PDF，再重开工程图检查尺寸及显示数据。外部 COM 测试程序创建样件，临时加载的插件注册补标、复核及模板命令，测试结束时移除命令。此测试不能证明复杂零件标注完整、图纸没有遮挡或运行绝不会崩溃。

## 离线运行

准备 Linux 主机和隔离的 Windows 11 测试虚拟机。虚拟机使用 Host-only 网络，无默认路由，已安装 SOLIDWORKS 2021 SP5.1、标准 GB 模板、.NET Framework 4.8 和支持 SDK 项目的 .NET SDK。使用已登录交互桌面的专用测试账户，关闭 SOLIDWORKS，配置 SSH 别名 `win11`，允许该账户注册测试任务和测试 COM 组件。脚本会更新专用目录 `%LOCALAPPDATA%\SWOffline` 和计划任务 `SWOffline-2021-Probe`，请勿与其他应用共用。

把 Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3 的原始 NuGet 包放在主机 `.offline-cache/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg`。脚本校验 SHA-256，Interop 库取自虚拟机本机安装目录。

```bash
./seed.sh
./sw.sh build
./stability.sh
./sw.sh drawing
./sw.sh status
./sw.sh remove
```

逐步运行，失败时先检查本地 reports 目录和虚拟机测试进程，避免并发操作。remove 仅移除测试任务。测试样件保存在虚拟机测试目录的 fixtures 子目录中。

## 模板配置

复制 [模板示例](offline/templates.json) 到 `offline/templates.local.json`，修改 default 为目标配置名，再运行 `./sw.sh build` 传送配置。没有本地配置时使用示例。每项指定唯一名称、工程图模板（.drwdot）、图纸格式（.slddrt）和纸张宽高（毫米）。可使用安装目录内的标准文件名或虚拟机本地绝对路径。缺失文件和非法配置会中止出图，加载后校验格式路径和实际纸幅。测试零件使用 gb_part.prtdot。可在虚拟机测试目录执行 TestTemplates.ps1 检查配置错误处理。

请勿提交真实图纸、模板文件、私有配置、日志、依赖包或软件安装文件。

详见 [V1 功能和验收计划](docs/V1.md)。

### 关联更新回归

`./sw.sh drawing` 在同一测试目录追加一张 1:2 视图的工程图，给一个通孔添加两个方向的原生坐标尺寸和带 TEST-THRU 第二行的孔标注。关闭该图后修改自建零件草图，使孔径由 10 mm 变为 12 mm，保存零件并重开该图。检查标注关联、坐标保持和两行文字位置。两个样图引用同一测试件，因此第一张图和 PDF 是改孔前的基线，留存的零件已改孔。重建后的第二张图只在内存中读取。本例不覆盖真实沉孔、阵列、断链修复或密集排版。

运行成功后在主机执行以下检查。测试会使用刚生成的本地报告，包含退出状态和标注数据被故意篡改的反例。

```bash
python3 tests/check_drawing.py reports/drawing.log
python3 -m unittest discover -s tests -v
```

### 文字避让回归

在 Linux 主机上使用 .NET 10 SDK 运行独立几何测试。它与 net48 探针共用 SheetGeometry.cs，无需启动 CAD。

```bash
dotnet run --project tests/geometry -c Release
```

虚拟机端的 drawing 测试会在自建 1:2 样图上移动孔注，使第二行与 30 mm 坐标标注重叠。读取每个片段的原生宽度、字高、角度和锚点，使用旋转矩形与线段计算纸面净距。只处理已验证的左下锚点和非反转文字，其他情况进入复核。孔注按上下方向尝试有限个位置，每次重建后重新读取实际引线及文字。测试包括重复运行和人为限制可用范围后的回退，仅在隔离样件上运行。尚未处理整张图的图框、中心线、其他视图和多组文字协同排版。

可在装有 Poppler 的主机上，用同一轮生成的三份测试 PDF 单独核对数字 30 和 TEST-THRU 的单词框交集。PDF 单词框是对指定文本的独立检查，不能证明整张图无碰撞。

```bash
python3 tests/check_overlap_pdf.py reports/half.pdf reports/overlap.pdf reports/resolved.pdf
```

### 密集坐标尺寸

运行 `./sw.sh build` 后执行 `./sw.sh dense`。该模式生成六孔测试件和已摆放视图的 1:2 工程图。每次打开同一个未标注源图，分别测试横向和纵向坐标组。测试保存到独立文件，校验源图字节不变、输出重开后的尺寸值、位置和关联。只操作脚本生成的样件。

对照组先关闭折弯，再调用 SOLIDWORKS 的 AutoJogOrdinate。随后固定零点，在保持顺序、最小间距和远端边界的条件下计算相对当前锚点的最小平方位移。当前 GB 样件用 1.30 倍字高估计文字占宽，加上 0.75 mm 净距和 0.25 mm 余量。该比例是样件校准参数，不适用于所有字体。无法满足约束时转复核，写入后校验失败时丢弃工作副本。

在主机用 Python 3 检查运行报告。可选的 PDF 对照检查需要将同一次生成的同名测试 PDF 放在 reports 目录，并安装 Poppler。

```bash
python3 tests/check_dense.py reports/dense.log
python3 tests/check_dense_pdf.py reports/tight.pdf reports/spaced.pdf
python3 tests/check_dense_pdf.py reports/y-tight.pdf reports/y-spaced.pdf
```

### 已有工程图补标与复核

`./sw.sh mixed` 在专用测试会话中创建一张已有宽度尺寸及 X 坐标组的工程图，关闭后复制成独立文件。在副本上核对现有基准、数值、坐标方向和几何关联，再补上 Y 组，检查重复运行以及输入孔集不匹配时的拒绝路径。SOLIDWORKS 返回外部草图线段时，用参考点中点与投影孔心匹配。当前限未旋转正视图、已确定的基准及规则通孔，无法确认的坐标组需要人工复核。

测试图使用七个通孔，其中两个直径规格分别为 3 和 5 mm，同规格测试孔按直径合并。该规则只适用于这个已知全是普通通孔的样件。沉孔、螺纹孔和方向不同的孔不能只按直径归并。数量前缀由测试程序按当前孔数写入，改动孔数量后仍需重算。

“复核当前图纸”命令对当前页的尺寸执行只读检查并列出标注名称。它不保存文件、不自动修复问题，也不能判断尺寸是否标全。自动测试直接调用同一读取逻辑，复核与定位交互由下方独立的 review 模式测试。

使用 Poppler 检查本次生成的 combined.pdf 和菜单交付的坐标图 PDF 时，将测试报告和两份 PDF 传给下列脚本。检查依赖本测试环境的中文孔注。

```bash
python3 tests/fetch_mixed.py
python3 tests/check_mixed.py reports/mixed.log reports/combined.pdf reports/draft.pdf
```

### 普通通孔及副本恢复

菜单“安装板助手 → 坐标补标与交付”提供两种确认方式。普通通孔选项仅适用于单实体矩形板。工程师须确认所有孔均为普通无螺纹贯穿孔。若有沉孔、盲孔、螺纹或其他加工要求，请勿选择。插件对孔壁两端、板厚、可见边、已有孔注及孔数做检查。当前支持样例的中文孔注格式，不确定时停止操作。

切回原图时不会沿用副本上的复核操作。手动关闭预览后，再次运行命令会提示复核失效，保留磁盘文件。需要彻底删除预览时请在副本内使用“放弃并删除副本”并确认。

```bash
./sw.sh holes
python3 tests/check_holes.py
```

该命令创建单独的测试模型，演练菜单补标并导出。随后为验证旧孔数检查，测试程序会在这个自建模型中再添加一个孔。取回的 PDF 反映改动之前的七孔状态。详见 [V1 验收范围](docs/V1.md)。

### 复核和模板窗口

在测试插件加载期间，菜单“安装板助手”包含三个命令。

- “坐标补标与交付”在已保存的单页、单正视图矩形板上确认左、下边基准，在原目录创建独立的 SWDraft 副本。按默认配置的净距排列缺失的整组孔位坐标。副本可调整，再运行同一命令可返回、放弃或确认另存。确认后输出到原文件名加“-复核”的新目录，目标存在时拒绝覆盖。选择“确认基准及普通通孔”可同时添加普通通孔孔注。尚不支持开窗、圆角、板厚或任意人工尺寸。测试期间只用于自建样件。
- “复核当前图纸”列出当前页的尺寸文字过近、压线、悬空和读取异常。选中一项后，点击“定位标注”或双击该项，窗口关闭并选中对应标注。此操作会改变选择和视图缩放。点击“关闭”可直接退出。
- “模板配置”从标准示例或已保存配置中读入多套模板。可复制后修改、移除、设为默认，并选择工程图模板和图纸格式。纸幅、视图比例、字体、字高、净距、小数位及标题栏字段映射可以保存。坐标补标读入默认净距，尚未将编辑器中的全部字段应用于正式出图。

默认写入本机用户目录 `%LOCALAPPDATA%\SWPlateAssistant\profiles.json`，替换前保留上一版 .bak。配置变更冲突需要关闭并重新打开。模板文件本身不会被编辑。构建时传送的 templates.json 仅作初始数据和探针样件配置。

使用标准两套 GB 示例，在独立的测试会话中运行下列命令。review 通过注册的命令 ID 触发窗口，向本次测试进程内的指定窗口发送按钮点击。它只使用本轮临时配置目录，不覆盖个人偏好。另可在虚拟机测试目录运行 TestProfileStore.ps1 验证本地存储。

```bash
./sw.sh build
./sw.sh review
python3 tests/check_review.py reports/review.log
./sw.sh remove
```
