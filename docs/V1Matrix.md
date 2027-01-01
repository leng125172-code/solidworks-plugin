# V1 全量验收矩阵

[目标、证据和里程碑](V1Scope.md) · [完整 45 列 CSV](V1Matrix.csv)

共 129 项。已通过 0，部分通过 74，未开发 49，失败 6，原生通过 0，待人工验收 0，待研发云验收 0。行数包括独立样件与专项检查，不代表功能完成率。

D 为历史安装包，C 为先行包。参考和探针仅供定位。基线 commit 指首次台账或参考源，不能代替构建 commit。待核表示没有可靠绑定。两入口分别记录运行和原生关联。完整字段和哈希见 CSV。通过项的运行编号见对应验收记录。

P02 的“水平 6，竖向 3”按参考页的 Y、Z 坐标读。安装版 A-A 剖视将 Y 投到竖向、Z 投到横向，须竖标 6、横标 3。两者都要核对斜边端点及方向。

## M0

|编号|类型|逐项预期|补标 / 新建|局部记录|版本或样件|状态|来源|
|---|---|---|---|---|---|---|---|
|N01|孔板·a4part|菜单选择 A4 竖版，1:1 主侧视、0.8:1 轴测、4 mm 字高，核对密集坐标净距、14 条侧视隐藏边、标题栏与图框|待验 / 部分|几何、尺寸、贯穿、数量、原生关联、SLDPRT关联、主视、侧视、轴测、重复执行、PDF|C/engload|部分通过|[S25](StructureTests.md#L25)|
|N02|孔板·precision|宋体、三位小数，板厚 8.125、X 30.125、Y 30.375，重开并检查 PDF，测试中降到两位小数，必须出现三处 P03，丢弃改动|待验 / 部分|几何、尺寸、数量、原生关联、SLDPRT关联、主视、侧视、轴测、重复执行、拦截、PDF|探针/9C684B2E/precision|部分通过|[S26](StructureTests.md#L26)|
|N03|孔板·largepart|320 × 200 × 32 mm 大板，自动选 1:2，标题栏比例一致，与小板同纸面投影，验证真实坐标与板厚随零件变化|待验 / 部分|几何、尺寸、数量、原生关联、SLDPRT关联、主视、侧视、轴测、重复执行、PDF|探针/6E80BDCB/largepart|部分通过|[S27](StructureTests.md#L27)|
|N04|孔板·frompart|仅打开已保存零件，插件新建 GB A3 三视图并补标，取消、重做、保护同名目标、核对零件字节、交付重开|待验 / 部分|几何、尺寸、贯穿、数量、原生关联、SLDPRT关联、主视、侧视、轴测、重复执行、PDF|探针/3F6AC710/frompart|部分通过|[S28](StructureTests.md#L28)|
|N05|孔板·holes|主视与侧视 2:1、轴测隐藏线、普通通孔分组、共享坐标和原图保护，孔数变化后拦截过期孔注|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、重复执行、拦截、PDF|C/engholes|部分通过|[S29](StructureTests.md#L29)|
|N06|孔板·stepped|七孔板，正反平底沉孔、平底盲孔、通孔分组，板厚从 8 改 12，重开核对关联与可见性|部分 / 待验|几何、尺寸、加工面、贯穿、深度、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、重复执行、PDF|D/engstepped|部分通过|[S30](StructureTests.md#L30)|
|N07|槽类·slots|单个横向腰形通槽，核对圆心距 24、槽宽 10、总长 34，取消预览、重复检查、同名保护|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、PDF|探针/E3AB9FBF/slots|部分通过|[S31](StructureTests.md#L31)|
|N08|槽类·slotmix|单个竖向腰形通槽配两孔，检查共用纵坐标和引线，槽宽从 10 改 12，圆心距 20 不变|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、PDF|探针/C51B2E02/slotmix|部分通过|[S32](StructureTests.md#L32)|
|N09|槽类·partslots|仅打开自建 SLDPRT，在 GB A3 上新建横竖双槽配孔图，主视 12 项、侧视 1 项、轴测显示隐藏线，在内存中仅改竖槽宽，重开后查共用坐标、横槽、孔注及引线间距，源零件字节不变|待验 / 部分|几何、尺寸、贯穿、数量、原生关联、SLDPRT关联、主视、侧视、轴测、改模重开、PDF|C/engslots|部分通过|[S33](StructureTests.md#L33) [S71](StructureTests.md#L71) [S73](StructureTests.md#L73)|
|N10|槽类·dualslot|一横一竖同宽通槽配两孔，核对共用坐标，竖槽宽改为 12，横槽宽保持 10，四端圆心不变|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、PDF|探针/C0AB5D4A/dualslot|部分通过|[S34](StructureTests.md#L34) [S71](StructureTests.md#L71) [S73](StructureTests.md#L73)|
|N11|槽类·offsetslot|竖槽偏离板中心 15 mm，与横槽和两孔共用坐标，改宽后先查零件实体圆心，再查工程图关联和两版 PDF|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、PDF|探针/3E77AA88/offsetslot|部分通过|[S35](StructureTests.md#L35) [S77](StructureTests.md#L77)|
|N12|槽类·slotguard|在未保存的测试图上封锁全部槽宽候选位置，检查 S17，再人为制造同排重叠，S16 定位两条尺寸，保留位置且无交付文件|待验 / 待验|拦截|探针/8F02B467/slotguard|部分通过|[S36](StructureTests.md#L36) [S109](StructureTests.md#L109)|
|N13|槽类·closeslot|第三槽移到 X=70，检查中槽和右槽尺寸线自动错层，中槽宽 10 改 12，复查槽边、隐藏线和上方总宽文字净距|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、PDF|C/engclose|部分通过|[S37](StructureTests.md#L37) [S110](StructureTests.md#L110)|
|N14|槽类·tripleslot|三条平行竖槽与两孔共用两行坐标，左 10、中 10 改 12、右 8，检查两侧尺寸、投影及标注间隙|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、PDF|探针/87359CE2/tripleslot|部分通过|[S38](StructureTests.md#L38) [S103](StructureTests.md#L103)|
|N15|槽类·parallelslot|并排双竖槽与左侧两孔共用两行坐标，左槽宽 10，右槽 10 改 12，孔注指向左下孔|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、PDF|探针/0A33097B/parallelslot|部分通过|[S39](StructureTests.md#L39) [S89](StructureTests.md#L89)|
|N16|开窗·partwindow|从零件新建单窗配两孔，主视 13 项加板厚，内存改窗后核对两轴、四角、原件和交付图字节|待验 / 部分|几何、尺寸、贯穿、数量、原生关联、SLDPRT关联、主视、侧视、轴测、改模重开、PDF|探针/D2FE7016/partwindow|部分通过|[S40](StructureTests.md#L40) [S123](StructureTests.md#L123)|
|N17|开窗·window|四圆角矩形通窗配两孔，核对四边坐标，R4 改 R5，窗边移动但孔位不变|部分 / 待验|几何、尺寸、贯穿、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、PDF|探针/C51B2E02/window|部分通过|[S41](StructureTests.md#L41) [S123](StructureTests.md#L123)|
|N18|组合板·partpanel|从零件新建通窗、普通孔和正反沉孔组合板，主视 17 项加板厚，内存改窗，核对正反孔注、隐藏边与坐标避让|待验 / 部分|几何、尺寸、加工面、贯穿、深度、数量、原生关联、SLDPRT关联、主视、侧视、轴测、改模重开、PDF|D/engpartpanel|部分通过|[S42](StructureTests.md#L42) [S123](StructureTests.md#L123) [S130](StructureTests.md#L130)|
|N19|组合板·panel|普通孔、同规格正反沉孔、通窗同时出现，主视图 17 项加板厚 1 项，核对 Y=25 界线避让、改窗、孔注和虚实线|部分 / 待验|几何、尺寸、加工面、贯穿、深度、数量、原生关联、SLDDRW关联、主视、侧视、轴测、改模重开、PDF|D/engpanel|部分通过|[S43](StructureTests.md#L43) [S123](StructureTests.md#L123) [S130](StructureTests.md#L130)|
|N20|单圆弧调节槽|分布半径 40，起角 330°，扫角 110°，宽 8 贯穿，圆心 (75,60)|部分 / 部分|几何、尺寸、加工面、贯穿、数量、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、重复执行、PDF|安装版/R159+R160|部分通过|[TC-SLOT-02](PlateBenchmarks.md#tc-slot-02)|
|N21|四向开口 U 槽|同板上、下、左、右各一处，宽 10，深 33 贯穿，核对槽口定位|部分 / 部分|几何、尺寸、加工面、贯穿、深度、数量、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、重复执行、PDF|安装版/R177+R179|部分通过|[TC-SLOT-03](PlateBenchmarks.md#tc-slot-03)|
|N22|正面圆角矩形盲腔|正面 36 × 22，四角 R3，深 6，参考余厚 (10)，左下定位 (17,26)|部分 / 部分|几何、尺寸、加工面、贯穿、深度、余厚、数量、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、剖面、重复执行、PDF|安装版/R185+R186|部分通过|[TC-SLOT-03](PlateBenchmarks.md#tc-slot-03)|
|N23|背面圆角矩形盲腔|背面 36 × 22，四角 R3，深 6，参考余厚 (10)，核对定位及方向|部分 / 失败|几何、尺寸、加工面、贯穿、深度、余厚、数量、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、背视、剖面、重复执行、PDF|安装版/R187+R189+R190|失败|[TC-SLOT-03](PlateBenchmarks.md#tc-slot-03)|
|Q81|偏置·竖槽加宽 10 → 12 mm 后的实体|半径 6 mm 的两端圆弧在上下表面分别出现，模型坐标 (15, −10)、(15, 10) mm|部分 / 待验|改模重开|探针/3E77AA88/offsetslot|部分通过|[S81](StructureTests.md#L81)|
|Q82|偏置·重新打开的工程图|两端圆心与模型一致，横槽仍宽 10 mm，X 为 0、15、27、55，Y 为 0、15、35、50|部分 / 待验|改模重开|探针/3E77AA88/offsetslot|部分通过|[S82](StructureTests.md#L82)|
|Q83|偏置·两份 A3 PDF|从纸面左上角量取，竖槽两侧直边 X 由 186、206 变为 184、208 mm，Y 范围均为 85 至 125 mm|部分 / 待验|改模重开|探针/3E77AA88/offsetslot|部分通过|[S83](StructureTests.md#L83)|
|Q93|并排·80 × 50 × 8 板|左下角为零点，主视 2:1，侧视 2:1，轴测 0.8:1|部分 / 待验|改模重开|探针/0A33097B/parallelslot|部分通过|[S93](StructureTests.md#L93)|
|Q94|并排·两个 Ø6 通孔|X=15，Y=15 和 35，合并孔注指向左下孔|部分 / 待验|改模重开|探针/0A33097B/parallelslot|部分通过|[S94](StructureTests.md#L94)|
|Q95|并排·两条竖槽|左 X=27，右 X=55，端点共用 Y=15 和 35，左宽 10，右宽从 10 到 12|部分 / 待验|改模重开|探针/0A33097B/parallelslot|部分通过|[S95](StructureTests.md#L95)|
|Q96|并排·主视图 PDF|左槽纸面 X 为 130 和 150，右槽从 186、206 变为 184、208，直边 Y 为 85 至 125|部分 / 待验|改模重开|探针/0A33097B/parallelslot|部分通过|[S96](StructureTests.md#L96)|
|Q97|并排·侧视图 PDF|从左上角量，孔壁 Y 为 79、91、119、131，相切边 Y 为 85、125，等宽槽轮廓 Y 为 75、135，加宽后增加 73、137|部分 / 待验|改模重开|探针/0A33097B/parallelslot|部分通过|[S97](StructureTests.md#L97)|
|Q160|engspace|无预置尺寸|部分 / 待验|拦截|D/engspace|部分通过|[S160](StructureTests.md#L160)|
|Q161|engxspace|下方已有总宽尺寸|部分 / 待验|拦截|D/engxspace|部分通过|[S161](StructureTests.md#L161)|
|Q171|工程图模板路径不存在|指明缺少 .drwdot|待验 / 部分|拦截|D/engtemplate|部分通过|[S171](StructureTests.md#L171)|
|Q172|图框路径不存在|指明缺少 .slddrt|待验 / 部分|拦截|D/engtemplate|部分通过|[S172](StructureTests.md#L172)|
|Q173|配置宽 425 mm，实际 A3 宽 420 mm|提示纸幅不符|待验 / 部分|拦截|D/engtemplate|部分通过|[S173](StructureTests.md#L173)|
|Q174|映射不存在的属性|提示缺少对应的零件属性|待验 / 部分|拦截|D/engtemplate|部分通过|[S174](StructureTests.md#L174)|
|Q175|48 位数字映射到宽 48 mm 的代号栏|T01 指明图样代号|待验 / 部分|拦截|D/engtemplate|部分通过|[S175](StructureTests.md#L175)|
|Q185|七孔板·(13,38)、(30,38)|2 × Ø4 贯穿，正面沉孔 Ø8 深 3|部分 / 待验|尺寸、数量、原生关联、SLDDRW关联、改模重开、重复执行、PDF|D/engstepped|部分通过|[S185](StructureTests.md#L185)|
|Q186|七孔板·(50,38)|Ø4 贯穿，反面沉孔 Ø8 深 3，外圆虚线|部分 / 待验|尺寸、数量、原生关联、SLDDRW关联、改模重开、重复执行、PDF|D/engstepped|部分通过|[S186](StructureTests.md#L186)|
|Q187|七孔板·(67,38)|Ø4 贯穿，正面沉孔 Ø8 深 4|部分 / 待验|尺寸、数量、原生关联、SLDDRW关联、改模重开、重复执行、PDF|D/engstepped|部分通过|[S187](StructureTests.md#L187)|
|Q188|七孔板·(13,12)|Ø4 贯穿，正面沉孔 Ø10 深 3|部分 / 待验|尺寸、数量、原生关联、SLDDRW关联、改模重开、重复执行、PDF|D/engstepped|部分通过|[S188](StructureTests.md#L188)|
|Q189|七孔板·(30,12)|原有 Ø4 贯穿|部分 / 待验|尺寸、数量、原生关联、SLDDRW关联、改模重开、重复执行、PDF|D/engstepped|部分通过|[S189](StructureTests.md#L189)|
|Q190|七孔板·(50,12)|Ø4 平底盲孔深 3|部分 / 待验|尺寸、数量、原生关联、SLDDRW关联、改模重开、重复执行、PDF|D/engstepped|部分通过|[S190](StructureTests.md#L190)|
|Q215| 删除 X 30 | C01，当前视图、X 方向、1 项、30 mm |部分 / 待验|拦截|C/engcoordgap|部分通过|[S215](StructureTests.md#L215)|
|Q216| 删除 Y 35 | C01，当前视图、Y 方向、1 项、35 mm |部分 / 待验|拦截|C/engcoordgap|部分通过|[S216](StructureTests.md#L216)|
|Q217| 删除 X 25 与 40 | C01，当前视图、X 方向、2 项、25、40 mm |部分 / 待验|拦截|C/engcoordgap|部分通过|[S217](StructureTests.md#L217)|
|Q218| 保留 X 80 终点并新增同一总宽线性尺寸 | C02，当前视图、X 组与模型不匹配 |部分 / 待验|拦截|C/engcoordgap|部分通过|[S218](StructureTests.md#L218)|

## M1

|编号|类型|逐项预期|补标 / 新建|局部记录|版本或样件|状态|来源|
|---|---|---|---|---|---|---|---|
|H01|普通通孔|Ø8 贯穿，与 09 等径，不能从几何判断是否同组，单独标注|待验 / 待验|拦截|探针/5E8C2284/定义反例|部分通过|[F8](Features.md#L8) [E7](../examples/README.md#L7) [S57](StructureTests.md#L57)|
|H02|平底盲孔|Ø10 平底盲孔深 12，不含锥面，余厚 8|待验 / 待验|拦截|探针/5E8C2284/定义反例|部分通过|[F8](Features.md#L8) [E8](../examples/README.md#L8) [S57](StructureTests.md#L57)|
|H03|钻尖盲孔|Ø8 盲孔有效深 12，钻尖 118°，钻尖长度不计入圆柱深度，尖端止于 14.4034|待验 / 待验|拦截|探针/5E8C2284/定义反例|部分通过|[F8](Features.md#L8) [E9](../examples/README.md#L9) [S57](StructureTests.md#L57)|
|H04|正面圆柱沉孔|Ø7 贯穿，正面 Ø13 深 5，外圆实线，台肩后余 15|待验 / 待验|拦截|探针/5E8C2284/定义反例|部分通过|[F8](Features.md#L8) [E10](../examples/README.md#L10) [S57](StructureTests.md#L57)|
|H05|反面圆柱沉孔|Ø7 贯穿，背面 Ø13 深 5，外圆虚线、内圆实线，台肩后余 15|待验 / 待验|拦截|探针/5E8C2284/定义反例|部分通过|[F8](Features.md#L8) [E11](../examples/README.md#L11) [S57](StructureTests.md#L57)|
|H06|锥形沉头|Ø7 贯穿，孔口 Ø14 × 90°，锥面直接从表面开始，锥段深 3.5|待验 / 待验|拦截|探针/5E8C2284/定义反例|部分通过|[F8](Features.md#L8) [E12](../examples/README.md#L12) [S57](StructureTests.md#L57)|
|H07|多级阶梯孔|Ø6 贯穿，Ø10 深 10，Ø15 深 4，同一表面为深度零点，两级台肩后余 10 和 16|部分 / 部分|几何、尺寸、加工面、贯穿、深度、数量、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、剖面、重复执行、PDF|安装版/engh07drawing+engh07part/第61-62轮|部分通过|[F8](Features.md#L8) [E13](../examples/README.md#L13) [S57](StructureTests.md#L57)|
|H08|锥孔|锥度 1∶10，小端 Ø8，连续锥面，大端 Ø10|部分 / 部分|几何、尺寸、加工面、贯穿、深度、余厚、数量、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、重复执行、PDF|安装版/engh08part+engh08drawing/第68轮|部分通过|[F8](Features.md#L8) [E14](../examples/README.md#L14) [S57](StructureTests.md#L57)|
|H09|销孔配合|Ø8 H7 贯穿销孔，H7 为样件指定配合，与 01 分组隔离|待验 / 待验|拦截|探针/5E8C2284/定义反例|部分通过|[F8](Features.md#L8) [E15](../examples/README.md#L15) [S57](StructureTests.md#L57)|
|H10|贯穿螺纹孔|M10 × 1.5 - 6H 贯穿，模型仅含 Ø8.5 底孔，底孔不能代替螺纹|部分 / 部分|几何、尺寸、加工面、贯穿、深度、数量、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、重复执行、拦截、PDF|安装版/engh13drawing/第52轮|部分通过|[F8](Features.md#L8) [E16](../examples/README.md#L16) [S57](StructureTests.md#L57)|
|H11|盲螺纹孔|M10 × 1.5 - 6H 有效深 12，底孔 Ø8.5 深 16，另有 118° 钻尖，尖端止于 18.5537|部分 / 部分|几何、尺寸、加工面、贯穿、深度、余厚、数量、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、重复执行、拦截、PDF|安装版/engh13drawing/第52轮|部分通过|[F8](Features.md#L8) [E17](../examples/README.md#L17) [S57](StructureTests.md#L57)|
|H12|锥底台肩|Ø14 直段深 4，锥底 90°，Ø8 深 14，钻尖 118°，单独识别台阶过渡和末端钻尖，锥肩止于 7，钻尖止于 16.4034|部分 / 部分|几何、尺寸、加工面、贯穿、深度、余厚、数量、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、重复执行、PDF|安装版/engh12part+engh12drawing/第68轮|部分通过|[F8](Features.md#L8) [E18](../examples/README.md#L18) [S57](StructureTests.md#L57)|
|H13|十二孔整板|120×90×20，4 列 3 行，01 与 09 等径异义，检查串组和遮挡|部分 / 部分|几何、尺寸、加工面、贯穿、深度、余厚、数量、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、改模重开、重复执行、PDF、视觉失败|安装版/engh13change/第55轮|失败|[E3](../examples/README.md#L3) [F8](Features.md#L8) [S57](StructureTests.md#L57)|
|P05|深孔|Ø4，沿长度方向贯穿 66|部分 / 部分|几何、尺寸、加工面、贯穿、数量、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、剖面、重复执行、拦截、PDF|安装版/R204+R207+R212+R213|部分通过|[F11](Features.md#L11) [S57](StructureTests.md#L57)|
|P06|交叉孔|Ø4 与 Ø6 在板厚中面相交|部分 / 部分|几何、尺寸、加工面、贯穿、数量、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、俯视、侧视、轴测、剖面、重复执行、PDF|安装版/R205+R206+R208+R209+R210+R211|部分通过|[F11](Features.md#L11) [S57](StructureTests.md#L57)|

## M2

|编号|类型|逐项预期|补标 / 新建|局部记录|版本或样件|状态|来源|
|---|---|---|---|---|---|---|---|
|B01|综合板·横向腰形通槽|横向腰形通孔，34 × 10，圆心距 24，不能写成总长|待验 / 待验|—|REF-B|未开发|[F22](Features.md#L22) [F10](Features.md#L10) [S54](StructureTests.md#L54)|
|B02|综合板·正面盲槽|正面盲槽，34 × 10 深 6，余厚 10|待验 / 待验|—|REF-B|未开发|[F23](Features.md#L23) [F10](Features.md#L10) [S54](StructureTests.md#L54)|
|B03|综合板·开口直槽|右边开口，宽 10，向内 33，板厚方向贯穿，长度量至外边|待验 / 待验|—|REF-B|未开发|[F24](Features.md#L24) [F10](Features.md#L10) [S54](StructureTests.md#L54)|
|B04|综合板·竖向腰形通槽|竖向腰形通孔，30 × 8，圆心距 22|待验 / 待验|—|REF-B|未开发|[F25](Features.md#L25) [F10](Features.md#L10) [S54](StructureTests.md#L54)|
|B05|综合板·斜盲槽|30° 斜槽，34 × 10 深 7，在槽轴坐标系量取|待验 / 待验|—|REF-B|未开发|[F26](Features.md#L26) [F10](Features.md#L10) [S54](StructureTests.md#L54)|
|B06|综合板·反面盲槽|背面盲槽，34 × 10 深 5，主视图虚线|待验 / 待验|—|REF-B|未开发|[F27](Features.md#L27) [F10](Features.md#L10) [S54](StructureTests.md#L54)|
|B07|综合板·相向未贯穿盲槽|正深 5，背深 6，34 × 10，中间仍有 5，不能合并成通槽|待验 / 待验|—|REF-B|未开发|[F28](Features.md#L28) [F10](Features.md#L10) [S54](StructureTests.md#L54)|
|B08|综合板·等圆角矩形通窗|36 × 22 贯穿窗，四角 R4，核对四段相切圆弧|待验 / 待验|—|REF-B|未开发|[F29](Features.md#L29) [F9](Features.md#L9) [S58](StructureTests.md#L58)|
|B09|综合板·阶梯槽|正面 38 × 16 深 4，下层 32 × 8 贯穿，分层核实边界及去除体积|待验 / 待验|—|REF-B|未开发|[F30](Features.md#L30) [F10](Features.md#L10) [S54](StructureTests.md#L54)|
|B10|综合板·双端开口燕尾槽|两端开口的燕尾槽，深 8，口宽 12，斜面与水平底面夹角 60°，底宽约 21.24，仅作参考。底部仍有 8|待验 / 待验|—|REF-B|未开发|[F31](Features.md#L31) [F12](Features.md#L12) [S55](StructureTests.md#L55)|
|X01|斜腰形通槽|槽轴角、端圆心、宽及贯穿，与斜盲槽区分|待验 / 待验|—|—|未开发|U [S54](StructureTests.md#L54) [S240](StructureTests.md#L240)|
|X02|并排双横槽|上、下两槽分别改宽，轴间距与共用坐标|待验 / 待验|—|—|未开发|U [S53](StructureTests.md#L53) [S99](StructureTests.md#L99)|
|X03|同轴首尾双横槽|核对四端点、间隔与同宽独立引用|待验 / 待验|—|—|未开发|U [S53](StructureTests.md#L53) [S99](StructureTests.md#L99)|
|X04|同轴首尾双竖槽|只改一端，检查两槽间隔及错层|待验 / 待验|—|—|未开发|U [S53](StructureTests.md#L53) [S99](StructureTests.md#L99)|
|X05|混向三槽|横、竖、斜互不串配|待验 / 待验|—|—|未开发|U [S53](StructureTests.md#L53) [S241](StructureTests.md#L241)|
|X06|同向四槽|逐槽宽和端点，不能截断到三槽|待验 / 待验|—|—|未开发|U [S53](StructureTests.md#L53)|
|X07|混向四槽|两横两竖同宽异位，保持独立引用|待验 / 待验|—|—|未开发|U [S53](StructureTests.md#L53)|
|X08|同向五槽及以上|参数化增加数量，核对全部引用与无解拦截|待验 / 待验|—|—|未开发|U [S53](StructureTests.md#L53)|
|X09|混向五槽及以上|加入斜槽，逐槽核对方向和关联|待验 / 待验|—|—|未开发|U [S53](StructureTests.md#L53) [S242](StructureTests.md#L242) [S243](StructureTests.md#L243)|

## M3

|编号|类型|逐项预期|补标 / 新建|局部记录|版本或样件|状态|来源|
|---|---|---|---|---|---|---|---|
|G01|直槽|宽 10，总长 50，深 6|待验 / 待验|—|REF-G|未开发|[F12](Features.md#L12) [S54](StructureTests.md#L54)|
|G02|T 形槽|口宽 10，底宽 20，颈深 6，总深 11|待验 / 待验|—|REF-G|未开发|[F12](Features.md#L12) [F32](Features.md#L32) [S55](StructureTests.md#L55)|
|G03|燕尾槽|口宽 12，深 8，斜面与槽底夹角 60°|待验 / 待验|—|REF-G|未开发|[F12](Features.md#L12) [S55](StructureTests.md#L55)|
|G04|轴上键槽|宽 8，总长 44，从轴顶起深 4|待验 / 待验|—|REF-G|未开发|[F13](Features.md#L13) [S56](StructureTests.md#L56)|
|G05|外卡簧槽|宽 2，槽底 Ø29，右端留边 8|待验 / 待验|—|REF-G|未开发|[F13](Features.md#L13) [S56](StructureTests.md#L56)|
|G06|端面密封槽|内径 Ø40，外径 Ø48，深 3|待验 / 待验|—|REF-G|未开发|[F13](Features.md#L13) [S56](StructureTests.md#L56)|
|G07|轴肩退刀槽|宽 4，槽底 Ø24，紧靠轴肩|待验 / 待验|—|REF-G|未开发|[F13](Features.md#L13) [S56](StructureTests.md#L56)|
|G08|环形油槽|4 处，宽 3，槽底 Ø29，节距 13|待验 / 待验|—|REF-G|未开发|[F13](Features.md#L13) [S56](StructureTests.md#L56)|
|G09|清角避让槽|型腔 40 × 24，深 10，四角各留 R3 避让|待验 / 待验|—|REF-G|未开发|[F13](Features.md#L13) [S56](StructureTests.md#L56)|

## M4

|编号|类型|逐项预期|补标 / 新建|局部记录|版本或样件|状态|来源|
|---|---|---|---|---|---|---|---|
|P01|等距倒角|两边各 3，45°|部分 / 部分|几何、尺寸、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、剖面、重复执行、PDF|安装版/R191+R192+R193+R194+R195|部分通过|[F7](Features.md#L7) [S58](StructureTests.md#L58)|
|P02|非等距倒角|水平 6，竖向 3|失败 / 部分|几何、尺寸、语义、原生关联、SLDDRW关联、SLDPRT关联、主视、侧视、轴测、剖面、重复执行、PDF|安装版/R196+R197+R198+R199|失败|[F7](Features.md#L7) [S58](StructureTests.md#L58)|
|P03|外圆角|外缘 R6|待验 / 待验|—|REF-P|未开发|[F7](Features.md#L7) [S58](StructureTests.md#L58)|
|P04|内圆角|台阶根部 R5|待验 / 待验|—|REF-P|未开发|[F7](Features.md#L7) [S58](StructureTests.md#L58)|
|P07|台阶|台阶宽 20，高 12|待验 / 待验|—|REF-P|未开发|[F14](Features.md#L14) [S58](StructureTests.md#L58)|
|P08|凸台|Ø24，高 12|部分 / 失败|几何、尺寸、语义、原生关联、SLDDRW关联、主视、侧视、轴测、剖面、重复执行、PDF|安装版/R200+R201+R202+R203|失败|[F14](Features.md#L14) [S58](StructureTests.md#L58)|
|P09|型腔|40 × 24，深 10|待验 / 待验|—|REF-P|未开发|[F14](Features.md#L14) [S58](StructureTests.md#L58)|
|P10|减重腔|两处 26 × 30，底厚 4|待验 / 待验|—|REF-P|未开发|[F14](Features.md#L14) [S58](StructureTests.md#L58)|
|P11|加强筋|筋厚 4，高 14|待验 / 待验|—|REF-P|未开发|[F14](Features.md#L14) [S58](StructureTests.md#L58)|
|P12|薄壁结构|侧壁和底面均厚 2|待验 / 待验|—|REF-P|未开发|[F14](Features.md#L14) [S58](StructureTests.md#L58)|
|X10|距离-角度倒角|选择参考边，换边后核对角度和起量方向|待验 / 待验|—|—|未开发|U [S58](StructureTests.md#L58)|
|X11|直角矩形通窗|四边坐标与贯穿，不补虚构圆角|待验 / 待验|—|—|未开发|U [S58](StructureTests.md#L58)|
|X12|不等圆角矩形通窗|逐角半径和数量，不合并为等圆角|待验 / 待验|—|—|未开发|U [S58](StructureTests.md#L58)|
|X13|多窗|直角与圆角窗同板，改一窗不串组|待验 / 待验|—|—|未开发|U [S58](StructureTests.md#L58)|
|X14|盲腔|加工侧、腔深与底厚，不能标贯穿|待验 / 待验|—|—|未开发|U [S58](StructureTests.md#L58)|

## M5

|编号|类型|逐项预期|补标 / 新建|局部记录|版本或样件|状态|来源|
|---|---|---|---|---|---|---|---|
|B11|槽窗综合板|150×160×16，10 处结构，11 个去除体，独立 T 形槽不计入|待验 / 待验|—|REF-B|未开发|[F16](Features.md#L16) [F18](Features.md#L18) [S59](StructureTests.md#L59)|
|X15|孔槽窗混合板|普通孔、沉孔、槽、窗共用坐标，板厚独立|待验 / 待验|—|—|未开发|U [S59](StructureTests.md#L59)|
|X16|孔槽窗密集板|加入正反结构、重叠、避让无解及取消|待验 / 待验|—|—|未开发|U [S59](StructureTests.md#L59)|
|X17|多窗多槽组合板|变更孔数、槽宽和窗角后核对全部引用|待验 / 待验|—|—|未开发|U [S59](StructureTests.md#L59)|
|V01|文字遮挡定位|逐对定位 20–25 至 40–45 五对尺寸|部分 / 待验|拦截|D/engreview|部分通过|[S143](StructureTests.md#L143)|
|V02|S16 预览错层|调整、定位两尺寸、恢复后取消，无输出|部分 / 待验|拦截|D/engblock|部分通过|[S149](StructureTests.md#L149) [S150](StructureTests.md#L150) [S151](StructureTests.md#L151) [S152](StructureTests.md#L152)|
|V03|人工位置保护|原总宽下移 6，保留 19 项并取消|部分 / 待验|尺寸、原生关联、SLDDRW关联、重复执行、PDF|D/engrepeat|部分通过|[S201](StructureTests.md#L201)|
|V04|缺失孔组补回|18 项仅补一组 6×Ø3，保护同名输出|部分 / 待验|尺寸、数量、原生关联、SLDDRW关联、重复执行、PDF|D/engrepeat|部分通过|[S202](StructureTests.md#L202) [S203](StructureTests.md#L203)|
|V05|七孔板改厚|8→12，保留六组孔注、17 项标注和虚实线|部分 / 待验|尺寸、原生关联、SLDDRW关联、改模重开、重复执行、PDF|D/engstepped|部分通过|[S192](StructureTests.md#L192) [S193](StructureTests.md#L193) [S194](StructureTests.md#L194)|
|V06|D01 丢标|删除已生成标注，阻止另存|部分 / 待验|拦截|D/engmissingdim|部分通过|U|
|V07|模板切换及恢复|多模板复制、纸幅、图框、视图比例、字高、精度及重启|待验 / 部分|重复执行、PDF|C/engsave+engload|部分通过|U|
|V08|标题栏映射|配置编辑器保存并重启，联动属性和版面净距|待验 / 部分|重复执行、PDF|D/engtitlesave+engtitleload|部分通过|U|
|V09|部署与回滚|安装、启用、卸载、降级、升级、验证原件与配置|待验 / 待验|重复执行|C/engmenu|部分通过|U|
|V10|退出与稳定性|冻结后完整重验，当前 14 轮 84 会话仅覆盖固定样件|部分 / 部分|重复执行、PDF|C/o1eqqma9|部分通过|U|
|V11|交付与同名保护|先确认基准，预览、调整、取消、未确认零导出，确认另存两份|部分 / 部分|重复执行、拦截、PDF|C/engholes+engslots|部分通过|U|
|V12|打印及复核|A3/A4 原尺寸核对中文、箭头、底图、隐藏线和标题栏，记录签核|部分 / 部分|重复执行、PDF|C/engholes+engload|部分通过|U|
|V13|配置迁移|跨版本保留多模板、属性映射和自定义图框，失败安全回退|待验 / 待验|—|—|未开发|U|
|V14|按需俯视|对齐主视并表达顶面特征，核对尺度、基准及不可见线|待验 / 待验|—|—|未开发|U|
|V15|按需背视|背面加工孔槽与主视同源，核对投影方向和引线，防止重复标注|待验 / 待验|—|—|未开发|U|
|V16|按需剖视|多级孔、T 形槽及燕尾槽核对剖切位置、角度、分层深度与余厚|待验 / 待验|—|—|未开发|U|
|V17|按需局部放大|密集小特征放大到可读比例，核对局部范围、索引与实体尺寸|待验 / 待验|—|—|未开发|U|
|V18|H21 含孔坐标预览|已有图及零件含孔仅预览时禁另存，调整与放弃可用，纯槽无孔免此限制|失败 / 待验|拦截失败|历史探针/待复验|失败|U|
|V19|V17 既有图缺板厚侧视|缺少表达板厚的侧视图时提示并停止，补视图后重试，原图不变|失败 / 待验|拦截失败|历史探针/待复验|失败|U|
