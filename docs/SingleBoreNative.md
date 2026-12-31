# 独立锥孔与锥底台肩孔 · 第 68 轮

仅验自建单孔件。每个特征位于 120 × 90 × 20 mm 板的原孔位，采用出厂模板。测试由安装版菜单出图并复核另存，直接读取原始 PDF 和工程图。工作图、重开图核对主视、侧视和轴测共三视图，剖视数为零。尚未核验改模重开、矩阵要求的轴剖、公司模板、工程师实操、实印或研发云。不能代替 H13 或 BM-01 至 BM-04。

Win10 离线，SOLIDWORKS 2021 SP5.1。安装版源 `2892f93b9c2c4a154d07052246e5d759de778873`，包 SHA-256 `e3fc534422002208f77abe3775811a8ad401167a291ad237ef18c0ae01392d22`。测试控制器 `3a3d824`，回执核验 `bf37479`。后续薄板螺纹变化未安装。

主机在原始安装版验收目录运行 `python3 -B tests/single_features.py <入口目录>`。先复算原件和交付文件哈希，核对控制器回执、PDF 符号和引线，再输出特征 JSON。孔壁几何来自模型，标注和引用来自重开图。锥尖末端由已核验的 20 mm 板厚和实测余厚相减得到。

四轮短测的命令为 `bash tests/run_installed.sh <安装候选目录> engh08part engh12part engh08drawing engh12drawing`，串行执行，退出码 0。四份原始 PDF 均已查看。出厂 A3 标题栏保留了未指定的材料、图名和图号占位符，A4 优先和正式模板仍待验。

## H08 · SLDPRT

主视孔口 X=105、Y=45 mm，正面，孔注核对值 `D10/D8:THRU,TAPER1:10`。孔壁 1 段，余厚 0 mm。纸幅 420x297 mm。保留原件，正常退出，主程序及监控进程零残留。

- 运行 `3d0968d3be3c4f5aa01913f84fd40ea8`，记录 SHA-256 `1b739c09e1b8638257f110adda0e61cf960e4c3aebe8df1a45d03a1bd5bb129e`。
- DLL SHA-256 `fa1e2374a9778029c4dae4925baa150f9f9631200a03c7ea6c19a8de96cf2150`，控制器 SHA-256 `697fc72fc83787d56a9f1ffe964b61bb2d51d03c8adc0e21c67497f6e13c3af9`。
- demo.SLDPRT SHA-256 `eebd7891a212fdefd0add67f34239e36785fa669d2e087d69101b89a2ab12a84`。
- demo-复核/demo-复核.SLDDRW SHA-256 `a01ebebd7c1c04ebbb3c62e7ba6250b8e440e564cb39f00f552fb8c31dee5a29`。
- demo-复核/demo-复核.pdf SHA-256 `835cfedddf7442b4756a3dff7d4efa8a13d3e92c0b74cb8acbdf199483bad7c9`。

## H12 · SLDPRT

主视孔口 X=105、Y=15 mm，正面，孔注核对值 `D8:Z14,D14:Z4,SHOULDER90,TIP118`。孔壁 4 段，余厚 3.596558 mm。纸幅 420x297 mm。保留原件，正常退出，主程序及监控进程零残留。

- 运行 `e81c9384e9b544a3a1ebcda6ca22fc60`，记录 SHA-256 `23ffe57d13f6d96b5e05c379779e27fd121740d3cd902b815644a15fdb23b139`。
- DLL SHA-256 `fa1e2374a9778029c4dae4925baa150f9f9631200a03c7ea6c19a8de96cf2150`，控制器 SHA-256 `697fc72fc83787d56a9f1ffe964b61bb2d51d03c8adc0e21c67497f6e13c3af9`。
- demo.SLDPRT SHA-256 `43a8352359ce318a4283bb10d4d1d11c00099c0ea020430c93be62557696e318`。
- demo-复核/demo-复核.SLDDRW SHA-256 `efb73e4b1b7be4930ce7b5f663b96c25eca9f86ffcb56dea5a65f47616291f5a`。
- demo-复核/demo-复核.pdf SHA-256 `16fd56a93e17731949307e794683bd97835fc26de2a236d56409835ec6a54b6c`。

## H08 · SLDDRW

主视孔口 X=105、Y=45 mm，正面，孔注核对值 `D10/D8:THRU,TAPER1:10`。孔壁 1 段，余厚 0 mm。纸幅 420x297 mm。保留原件，正常退出，主程序及监控进程零残留。既有 X 坐标保留，重复执行无变化。

- 运行 `398b83d16fc74da5badbf45a9fccd0a9`，记录 SHA-256 `e5e6bf126854fd96857390705085e23c4a31bd9bd2a77cc4ecac160eed9941be`。
- DLL SHA-256 `fa1e2374a9778029c4dae4925baa150f9f9631200a03c7ea6c19a8de96cf2150`，控制器 SHA-256 `697fc72fc83787d56a9f1ffe964b61bb2d51d03c8adc0e21c67497f6e13c3af9`。
- demo.SLDPRT SHA-256 `0d6f33739600aa99d0c436e2f7b1fcda9cd59f36ea91f347c66cb484ace60267`。
- demo-复核/demo-复核.SLDDRW SHA-256 `4ba5fe2e718c323893c013f08ec73f9bb3bab0385c32b03fa3cc3f8abb071575`。
- demo-复核/demo-复核.pdf SHA-256 `f44fa655946a0867465ef7c504217deffb1bc243b52ceecd3f21270b307ffbcf`。
- demo.SLDDRW SHA-256 `7725d70ee1599e2dd16753ca7c395fbdf7d9a25ee9dca51c4ff2d812ea0c948c`。

## H12 · SLDDRW

主视孔口 X=105、Y=15 mm，正面，孔注核对值 `D8:Z14,D14:Z4,SHOULDER90,TIP118`。孔壁 4 段，余厚 3.596558 mm。纸幅 420x297 mm。保留原件，正常退出，主程序及监控进程零残留。既有 X 坐标保留，重复执行无变化。

- 运行 `b50b9bef9cf34b36aaec58de3fb57fc3`，记录 SHA-256 `920682b97c7b6571c2f0eeac72be0aa79a714984f0d588d17b0569d37eb30c13`。
- DLL SHA-256 `fa1e2374a9778029c4dae4925baa150f9f9631200a03c7ea6c19a8de96cf2150`，控制器 SHA-256 `697fc72fc83787d56a9f1ffe964b61bb2d51d03c8adc0e21c67497f6e13c3af9`。
- demo.SLDPRT SHA-256 `5cd28cf4f5b8c946b3dc9092cd11e7139dd3d329bc29ad9a1df56bfd496e140c`。
- demo-复核/demo-复核.SLDDRW SHA-256 `2759788eb27664fdf27f083329a3fb34545ec527a89bfb06acadde7bd0f8dfc3`。
- demo-复核/demo-复核.pdf SHA-256 `e0585f46c61295de724a38bdaf103ea386572ebc96df27598496d0d636e7aefc`。
- demo.SLDDRW SHA-256 `f028474cc1968a209adb3b3b8720704688805920d28a8c2a6013878fc826ea00`。
