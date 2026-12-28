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
