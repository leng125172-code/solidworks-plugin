# Solidworks插件

[安装板助手操作步骤与输出格式](docs/EngineerReview.md#第一次使用) · 复核后可单选或多选 SLDDRW、PDF、DWG、DXF。

[A4 前四页 R1、A3 十二孔板 R2](docs/PrintReference.pdf) · [五张样件与试印方法](docs/PrintReference.md)

[V1 验收图册（PDF）](docs/V1Atlas.pdf) · [按图号验证](docs/V1Atlas.md) · [129 项验收矩阵](docs/V1Matrix.md)

**V1 全量硬目标**　[目标与发布规范](docs/V1Scope.md) · [板类 P0 验收](docs/PlateBenchmarks.md) · [逐项验收矩阵](docs/V1Matrix.md) · [完整 CSV](docs/V1Matrix.csv)。安装板为先行工程师测试候选，完整 V1 尚未达标。

**出图验收目标**　新建默认 A4 竖版，必要时用 A3。十二孔板以第 5 页 R2 为准，侧视在主视右侧，轴测在右下，用坐标和孔口引线直接标注。按实际纸幅试印另验。见[纸幅与五项验收要求](docs/V1Scope.md#纸幅加工表达与打印验收)。历史冻结候选默认仍为 GB-A3，开发探针已在普通通孔板新建入口验证 A4 优先。

面向机加工工程图的自动标注与排版项目。当前公开代码包含 **SOLIDWORKS 2021 SP5.1 安装板助手候选版**、离线安装脚本和自动化测试。尚未完成生产验收。请只在专用测试环境中运行。

## 版本路线

- **V1** 自动出图、模板配置、原生尺寸标注和排版，工程师人工复核。无需 OpenCV 或大模型。
- **V2** 增加 OpenCV 渲染结果检查，提示可能的文字遮挡。
- **V3** 按需使用大模型辅助复核，保留人工确认。

## 验证范围

支持在已有工程图副本上补标，以及从零件按模板创建工程图。Win10 的 D01 历史安装版完成 15 轮、90 次会话长测，C01/C02 先行包另通过 14 轮、84 次会话，覆盖普通孔板、密集三槽、横竖双槽和 A4 模板重启。另行实测正反沉孔与开窗组合板两个入口、五组文字重叠定位。试验使用自建样件，程序触发插件菜单。具体覆盖范围及限制见 [V1 验收记录](docs/V1.md)和[结构测试](docs/StructureTests.md)。

- [安装、卸载与回滚](packaging/README.md)
- [工程师离线看图与实操复核](docs/EngineerReview.md)
- [安装版六会话及八小时测试](docs/V1.md#安装版六会话回归与长测)

## 离线运行

准备 Linux 主机和隔离的 Windows 测试虚拟机。虚拟机使用 Host-only 网络，无默认路由，已安装 SOLIDWORKS 2021 SP5.1、标准 GB 模板、.NET Framework 4.8 和支持 SDK 项目的 .NET SDK。使用已登录交互桌面的专用测试账户，关闭 SOLIDWORKS，配置 SSH 别名 `win10`（其他专用测试机请在整个测试会话中统一设置 `SW_TEST_HOST`），允许该账户注册测试任务和测试 COM 组件。脚本会更新专用目录 `%LOCALAPPDATA%\SWOffline` 和计划任务 `SWOffline-2021-Probe`，请勿与其他应用共用。

离线 SDK 可以解压到测试账户的 `%LOCALAPPDATA%\SWOfflineSdk`，构建脚本仅在本次进程中优先使用它。原生测试需要保持桌面登录、解锁且无人操作。启动期间每五秒采集一次资源监控进程 CPU 时间，要求同一进程至少三个样本且首末间隔至少九秒。平均占用达到单个逻辑核的 50% 时中止，这是捕获持续满核异常的测试阈值。退出后仍有监控进程也会判失败。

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

## 从已保存的零件出图

在测试环境打开单实体安装板 SLDPRT。将标准正视图对应的加工面、左边和下边基准核对清楚，选择“安装板助手 → 出图、补标与另存”。按实际加工要求选择坐标预览或同时补孔注。预览后再次执行同一命令，可继续调整、放弃或确认另存。目标目录已存在时不会覆盖。

使用 `tests/run_plate.sh frompart largepart` 单独验证。当前实测为普通通孔板和 GB A3 默认配置，可按纸幅、标注空间和禁放区自动选择比例，也可关闭自动比例并指定固定值。新建图按配置应用尺寸字高和线性精度，字体留空时继承工程图模板。新图支持标题栏属性链接，交付前仍需人工核对。[操作范围与验证项目](docs/V1.md)。

## 模板配置

**PDF 字体提示**　当前测试环境中，微软雅黑（Microsoft YaHei）可能导致导出成功但孔注缺字。插件在交付前拦截这类尺寸字体，详见 [P04 检查与复验](docs/V1.md#p04-尺寸字体与-pdf-缺字)。

复制 [模板示例](offline/templates.json) 到 `offline/templates.local.json`，修改 default 为目标配置名，再运行 `./sw.sh build` 传送配置。没有本地配置时使用示例。每项指定唯一名称、工程图模板（.drwdot）、图纸格式（.slddrt）和纸张宽高（毫米）。可使用安装目录内的标准文件名或虚拟机本地绝对路径。缺失文件和非法配置会中止出图，加载后校验格式路径和实际纸幅。测试零件使用 gb_part.prtdot。可在虚拟机测试目录执行 TestTemplates.ps1 检查配置错误处理。

在插件“模板配置”中设置四周统一的图框边距，在“文字禁放区”中逐行填写名称、左下角 X、Y 和矩形宽高。坐标从纸张左下角量起，单位 mm。区域可用于标题栏、技术要求和修订表。选中行后按 Delete 可删除。默认 GB A3 示例按 420 × 297 横版设置 10 mm 边距和右下角 180 × 56 mm 标题栏，左下角为 (230, 10)。请按实际图框校准。GB A4 竖版示例采用 10 mm 图框边距，底部预留 190 × 56 mm，左下角为 (10, 10)。既有个人配置不会自动更新。

补标采用开始预览时的默认配置，要求图纸格式路径和纸幅均匹配。未匹配时显示人工检查提示。自动摆放新孔注时跳过与已配禁放区冲突的文字位置。交付前对所有视图中的尺寸文字复查，命中时阻止交付，可在“复核当前图纸”中定位。禁放区不检查引线、普通注释或视图轮廓，也不能识别同路径文件内的图框变更。

请勿提交真实图纸、模板文件、私有配置、日志、依赖包或软件安装文件。

详见 [V1 功能和验收计划](docs/V1.md)。

### 关联更新回归

`./sw.sh drawing` 在同一测试目录追加一张 1:2 视图的工程图，给一个通孔添加两个方向的原生坐标尺寸和带 TEST-THRU 第二行的孔标注。关闭该图后修改自建零件草图，使孔径由 10 mm 变为 12 mm，保存零件并重开该图。检查标注关联、坐标保持和两行文字位置。两个样图引用同一测试件，因此第一张图和 PDF 是改孔前的基线，留存的零件已改孔。重建后的第二张图只在内存中读取。本例不覆盖真实沉孔、阵列、断链修复或密集排版。

运行成功后在主机执行以下检查。测试会使用刚生成的本地报告，包含退出状态和标注数据被故意篡改的反例。

```bash
python3 tests/check_drawing.py reports/drawing.log
python3 -m unittest discover -s tests -v
```

全量 Python 回归还会回放本机 `reports/` 下的历史原生文件，包括已退役的单视图反例。只克隆仓库或只执行一次 `drawing` 会缺少这些证据。保留缺件报错，禁止用新图覆盖旧反例。

已安装 Python 测试依赖和 Poppler 后，可以在干净仓库先独立核对 [板类 P0](docs/PlateBenchmarks.md) 的普通孔、螺纹格式及回执拦截逻辑。这组离线测试使用模拟回执，不会启动 SOLIDWORKS。实际菜单交付记录见 [BM-02](docs/Bm02Native.md) 和 [十二孔板](docs/H13Native.md)。

```bash
PYTHONPATH=tests${PYTHONPATH:+:$PYTHONPATH} python3 -B -m unittest test_installed_bm02 test_compare_bm02 test_bm02_conflict test_h13_threads test_trial_capture.Capture.test_bm02_plain_installed_part_only test_trial_capture.Capture.test_bm02_conflict_only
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

开发探针的七孔板使用主视、侧视和带隐藏线的轴测图，比例分别为 2:1、2:1 和 0.8:1。含孔图仅预览坐标时显示 H21，禁止交付。已有工程图缺少板厚侧视时显示 V17，保留原图。mixed 在独立副本上额外生成 combined.pdf。使用 Poppler 检查该对照图，菜单正式出图另用 holes 与 frompart 验证。旧版单视图 draft.pdf 仅作反例，归档在本地 reports/legacy-single-view/。

```bash
python3 tests/fetch_mixed.py
python3 tests/check_mixed.py reports/mixed.log reports/combined.pdf
```

### 孔注及副本恢复

菜单“安装板助手 → 出图、补标与另存”提供两种确认方式。“预览尺寸”只补坐标及可识别的侧视板厚。“标尺寸和孔注”还可处理单实体矩形板的普通通孔、单级圆柱沉孔和平底盲孔。工程师须先确认孔无螺纹，锥底孔、锥形沉头孔及多级孔请人工核对。存在背面加工时，在工作副本的主视图开启隐藏线可见，使反面沉孔外圆呈虚线。插件对孔壁两端、板厚、可见边、已有孔注及孔数做检查。当前支持样例的中文孔注格式，不确定时停止操作。

切回原图时不会沿用副本上的复核操作。手动关闭预览后，再次运行命令会提示复核失效，保留磁盘文件。需要彻底删除预览时请在副本内使用“删除临时副本”并确认。

```bash
./sw.sh holes
python3 tests/check_holes.py
```

该命令创建单独的测试模型，演练菜单补标并导出。随后为验证旧孔数检查，测试程序会在这个自建模型中再添加一个孔。取回的 PDF 反映改动之前的七孔状态。详见 [V1 验收范围](docs/V1.md)。

### 复核和模板窗口

在测试插件加载期间，菜单“安装板助手”包含三个命令。

- “出图、补标与另存”在已保存的单页矩形板工程图上确认左、下边基准，在原目录创建独立的 SWDraft 副本。按默认配置的净距排列缺失的整组孔位坐标。副本可调整，再运行同一命令可返回、放弃或确认另存。确认后输出到原文件名加“-复核”的新目录，目标存在时拒绝覆盖。选择“标尺寸和孔注”可同时添加孔注。支持识别一个主视图、一个可选侧视图和一个可选等轴测图。侧视图检查板厚，轴测图不新增尺寸。模板中的“轴测图显示隐藏线”默认开启，适用于各类安装板。已有图默认保留原显示设置，勾选“应用到已有图副本”才在预览中切换。可识别一个直壁等圆角矩形通窗与普通通孔组合。多窗、异形窗、外轮廓圆角和任意人工尺寸尚未覆盖。测试期间只用于自建样件。
- “复核当前图纸”列出当前页的尺寸文字过近、压线、纸边越界、禁放区冲突、跨视图冲突、悬空和读取异常。多视图中以其他视图的实体投影矩形检查文字和显示线段，轴测图空白角落可能需要人工核对。选中一项后，点击“定位标注”或双击该项，窗口关闭并选中对应标注。此操作会改变选择和视图缩放。点击“关闭”可直接退出。
- “模板配置”从标准示例或已保存配置中读入多套模板。可复制后修改、移除、设为默认，并选择工程图模板和图纸格式。纸幅、视图比例、字体、字高、净距、小数位及标题栏字段映射可以保存。坐标补标读入默认净距，尚未将编辑器中的全部字段应用于正式出图。

默认写入本机用户目录 `%LOCALAPPDATA%\SWPlateAssistant\profiles.json`，替换前保留上一版 .bak。配置变更冲突需要关闭并重新打开。模板文件本身不会被编辑。构建时传送的 templates.json 仅作初始数据和探针样件配置。

使用标准两套 GB 示例，在独立的测试会话中运行下列命令。review 通过注册的命令 ID 触发窗口，向本次测试进程内的指定窗口发送按钮点击。它只使用本轮临时配置目录，不覆盖个人偏好。另可在虚拟机测试目录运行 TestProfileStore.ps1 验证本地存储，运行 TestProfileEditor.ps1 验证[模板切换、错误定位与跨进程保存](docs/V1.md#模板切换与错误定位)。

```bash
./sw.sh build
./sw.sh review
python3 tests/check_review.py reports/review.log
./sw.sh remove
```

### 多视图与加工面验证

V1 安装板样件采用主视图、侧视图和轴测图同页的组合，详见 [视图与标注分工](docs/V1.md#安装板视图组合与尺寸分工)。已有图按模型引用和投影方向识别视图，保留原布置。测试环境只运行自建样件。

```bash
./sw.sh views
python3 tests/check_views.py views
./sw.sh bores
python3 tests/check_views.py bores
./sw.sh stepped
python3 tests/check_views.py stepped
```

`views` 使用已建图副本和插件菜单，验证普通通孔、坐标、板厚及无新增标注的轴测图。`bores` 是独立接口试验，验证正面、反面沉孔、平底盲孔和通孔。另有 `stepped` 通过插件菜单运行混合孔型样件，验证已有孔注保留、补标、坐标去重与关联重读。三个测试均检查保存重开和正常退出。PDF 文件只按测试报告中的样件编号取回本机，禁止发布真实图纸。

[十二孔测试板与打印对照样张的生成方法](examples/README.md)涵盖同径异用途、加工面、沉孔锥面和钻尖深度。

[四类机加工特征及槽类验收清单](docs/Features.md)

单个横向腰形通槽的副本补标可用 `./sw.sh slots` 和 `python3 tests/check_slots.py` 验证。参见 [V1 验收记录](docs/V1.md)。

竖向腰形通槽与两处普通通孔的组合测试使用 `./sw.sh slotmix`，再运行 `python3 tests/check_slots.py slotmix`。测试仅修改本次生成的临时零件，对照改宽前后的 PDF、原生尺寸和工程图文件。

### 外形尺寸与图框回归

矩形板补标会核对主视图的独立总宽、总高及关联边。缺失时在新建坐标组末端标注最远外边。已有组不完整或基准不同会提示复核。测试样件用横槽保留总高、竖槽保留总宽，分别检查另一方向的外形尺寸和重复标注。标题栏重复检查仅适配测试用 GB A3 图框，工程师仍需复核自己的模板。

在空闲的专用离线桌面运行 `./sw.sh build`，再运行 `tests/run_plate.sh`。可用 `tests/run_plate.sh slots slotmix` 仅跑两组槽样件。脚本串行检查菜单操作、退出和 PDF。遇到失败会停止，先用 `./sw.sh status` 核对进程、报告及任务状态。不要因宿主机等待中断而重复启动测试。

### 中断与报告归档

每轮使用独立编号。宿主机将旧的同名报告移动到 `reports/runs/<模式>-<编号>/previous.log`，本轮输出写在同目录的 `output.log`。SSH 失败时输出可能不完整，必要时用 `./sw.sh status` 核对虚拟机任务状态和编号。虚拟机在下次测试前将上一份 result.json 移至本地 history 目录。以上文件均不发布。

只有远端控制脚本成功返回、编号与模式相符且通过退出检查，才会生成本次的 `reports/<模式>.log`。还需要单独执行对应的图纸和 PDF 检查。控制端等待超时时，如无法确认任务已停止，保留现场，不在任务运行中注销插件。任何 CAD 残留都应先排查，不因等待超时重复启动。

在测试脚本目录运行 `TestTrialState.ps1` 可模拟任务状态及归档。Linux 主机用 `PYTHONPATH=tests python3 -m unittest test_trial_capture` 模拟 SSH 返回。这两项检查都不启动 SOLIDWORKS。

### 四圆角矩形通窗

在默认 GB A3 模板下运行 `./sw.sh window`，再执行 `python3 tests/check_window.py`。测试从已保存的三视图安装板开始，通过插件命令预览、取消、重做和另存。工程师确认左、下边基准，窗边纳入坐标组，左上角关联原生半径，四处等圆角共用一条水平文字标注。模板和图纸须能容纳该标注，狭小开窗应人工复核。自建测试件在交付重开后改变圆角半径并移动窗边，复查原生尺寸、轮廓和 PDF。

单窗与正反面沉孔组合使用 `tests/run_plate.sh panel`，覆盖两组同规格但加工方向不同的孔注、背面外圆虚线、窗内文字避让和改模重开。腰形通槽支持单槽及一横一竖的分离双槽。运行 `tests/run_plate.sh dualslot` 复查双槽配孔与独立改宽。[槽类原生验收范围与组合板预期](docs/V1.md)。

[按结构运行出图测试](docs/StructureTests.md) · 使用 `python3 tests/structure_suite.py` 查看孔板、槽类、开窗和组合板的独立测试计划。
