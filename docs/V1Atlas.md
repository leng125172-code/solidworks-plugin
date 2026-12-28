# V1 图册与验证顺序

[打开 32 页验收图册](V1Atlas.pdf) · [逐项矩阵](V1Matrix.md) · [发布条件](V1Scope.md)

以同一图号的图例、清单预期和设计记录作为测试输入。第 1 页目录可跳转，书签按分组定位。第 2 页规定两个入口的测试顺序。第 30 页每个运行各填一份，31–32 页为 A4 试印附页，前 30 页为 A3。插图页内原页码属于各个分册，以下采用 PDF 文件页码。

|页|图号|样件与检查|
|---|---|---|
|3–4、9–10|H01–H13|十二孔板及剖面，另核对设计指定的销孔配合、螺纹和有效深度|
|5、11–12|G01–G09|独立槽样件，逐个检查轴测和截面，含 T 形槽及燕尾槽|
|6–7、13–14|B01–B11|槽窗综合板，核对十处结构、双面余厚、倒扣和槽口|
|8、15–16|P01–P12|边缘、通道与实体轮廓。图 8 对应原 slots-4.png，使用矢量原页|
|17–29|X、N、Q、V|按清单另备扩展样件、双入口原生测试、专项反例和跨项验收|

## 验证

1. 启动前运行 `python3 tests/v1_atlas.py --cases holes frompart draftonly`。直接用 `tests/run_plate.sh` 也会先核对 PDF、清单、参考源哈希及 125 个图号的字段，并列出对应测试。文件漂移或行内容不符会在调用 CAD 前停止。没有映射的控制试验仅作专项记录。
2. 使用 FreeCAD Python 运行 `examples/grooves.py` 后运行 `tests/check_reference_solids.py`。对第 8 页的 12 个 STEP 逐一读回核对，不依赖生成时的 JSON。运行 `dotnet run --project tests/geometry -c Release` 验证孔槽截面。两者均只提供几何证据。
3. 逐项对同一模型、配置、方向与尺寸做原生实测。七孔板 N05 不替代 H13，单独交叉孔 P06 不能由普通孔板证明。对未开发项保留原状态。复核原生尺寸和关联后再查 PDF 与实印。按矩阵的 45 个字段留证，图册只展示其中的检查要点。

## 重建

在 examples 下依次运行 FreeCAD Python 脚本 hole_plate.py、slot_plate.py、grooves.py，再用系统 Python 与 pycairo、Noto Sans CJK SC 运行 holes.py、plate_sheet.py、slot_sheet.py。在仓库根目录用含 ReportLab、pypdf 的 Python 运行 `tests/v1_atlas.py --write`。需安装 DroidSansFallbackFull、DejaVuSans 和 Poppler。重建时逐页渲染对比 8 张原始矢量参考页，再检查清单和签核页。仅在评审后提交 PDF 和哈希。严禁用工程师原图或非脱敏素材替换自建参考。

### 第 8 页 P05 / P06 深孔与交叉孔

验收清单在第 15 页。运行 `tests/run_channels.sh` 复测本地几何；如系统 Python 缺少 FreeCAD 模块，将 `FREECAD_USR` 指到包含 bin/python 和 lib/FreeCAD.so 的目录。需先按下节生成自建 STEP。此命令不启动 CAD，也不更改冻结包。

|样件|实际入口与出口|通过孔轴的剖切面|应保留的材料|
|---|---|---|---|
|P05 deep.step|X 轴两端 Ø4，跨度 66|沿 Y 从最小端 20 mm 处取 XZ 截面|两块 66 × 6，合计 792 mm²|
|P06 cross.step|X 轴 Ø4 跨度 66，Y 轴 Ø6 跨度 40|沿 Z 从最小端 8 mm 处取 XY 截面|四块 30 × 18，合计 2160 mm²|

只凭孔口顺序无法认定进刀面。两端圆边与孔壁须同轴同径，交叉孔须检查轴线共面及交叠体积。错层分离、相切、偏心相通和缺失出口均不能套用共面贯穿图。偏心相通仍需另建剖面和判据。

`examples/channel_probe.py --check` 直接读回两份 STEP，另建八个内存对照，按当前几何内核对照两份 CSV。更换内核发生差异时先核查模型和精度，再评审是否更新数据。C# 检查器只接收外包围盒、实体体积和孔口信息，另用实际布尔切片核对剖面方向、位置、区域边界和面积。开口次序反转、平移、同径和轴向置换另验。读取器在两个菜单入口预检侧向孔壁，C31/C32 表示截面或实体不满足条件，C33 表示识别后尚需原生剖视与关联标注。没有对应的安装版原生交付证据时，保持矩阵原状态。
