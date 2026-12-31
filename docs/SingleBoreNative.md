# 独立锥孔与锥底台肩孔 · 第 68 轮

仅验自建单孔件。每个特征位于 120 × 90 × 20 mm 板的原孔位，采用出厂模板。测试由安装版菜单出图并复核另存，直接读取原始 PDF 和工程图。工作图、重开图核对主视、侧视和轴测共三视图，剖视数为零。尚未核验改模重开、矩阵要求的轴剖、公司模板、工程师实操、实印或研发云。不能代替 H13 或 BM-01 至 BM-04。

Win10 离线，SOLIDWORKS 2021 SP5.1。安装版源 `2892f93b9c2c4a154d07052246e5d759de778873`，包 SHA-256 `e3fc534422002208f77abe3775811a8ad401167a291ad237ef18c0ae01392d22`。测试控制器 `3a3d824`，回执核验 `bf37479`。后续薄板螺纹变化未安装。

主机在原始安装版验收目录运行 `python3 -B tests/single_features.py <入口目录>`。先复算原件和交付文件哈希，核对控制器回执、PDF 符号和引线，再输出特征 JSON。孔壁几何来自模型，标注和引用来自重开图。锥尖末端由已核验的 20 mm 板厚和实测余厚相减得到。

## H08 · SLDPRT

主视孔口 X=105、Y=45 mm，正面，孔注核对值 `D10/D8:THRU,TAPER1:10`。孔壁 1 段，余厚 0 mm。纸幅 420x297 mm。保留原件，正常退出，主程序及监控进程零残留。

- 运行 `3d0968d3be3c4f5aa01913f84fd40ea8`，记录 SHA-256 `1b739c09e1b8638257f110adda0e61cf960e4c3aebe8df1a45d03a1bd5bb129e`。
- DLL SHA-256 `fa1e2374a9778029c4dae4925baa150f9f9631200a03c7ea6c19a8de96cf2150`，控制器 SHA-256 `697fc72fc83787d56a9f1ffe964b61bb2d51d03c8adc0e21c67497f6e13c3af9`。
- demo.SLDPRT SHA-256 `eebd7891a212fdefd0add67f34239e36785fa669d2e087d69101b89a2ab12a84`。
- demo-复核/demo-复核.SLDDRW SHA-256 `a01ebebd7c1c04ebbb3c62e7ba6250b8e440e564cb39f00f552fb8c31dee5a29`。
- demo-复核/demo-复核.pdf SHA-256 `835cfedddf7442b4756a3dff7d4efa8a13d3e92c0b74cb8acbdf199483bad7c9`。

## H12 · SLDPRT

主视孔口 X=105、Y=15 mm，正面，孔注核对值 `D8:Z14,D14:Z4,SHOULDER90,TIP118`。孔壁 4 段，余厚 3.59656 mm。纸幅 420x297 mm。保留原件，正常退出，主程序及监控进程零残留。

- 运行 `e81c9384e9b544a3a1ebcda6ca22fc60`，记录 SHA-256 `23ffe57d13f6d96b5e05c379779e27fd121740d3cd902b815644a15fdb23b139`。
- DLL SHA-256 `fa1e2374a9778029c4dae4925baa150f9f9631200a03c7ea6c19a8de96cf2150`，控制器 SHA-256 `697fc72fc83787d56a9f1ffe964b61bb2d51d03c8adc0e21c67497f6e13c3af9`。
- demo.SLDPRT SHA-256 `43a8352359ce318a4283bb10d4d1d11c00099c0ea020430c93be62557696e318`。
- demo-复核/demo-复核.SLDDRW SHA-256 `efb73e4b1b7be4930ce7b5f663b96c25eca9f86ffcb56dea5a65f47616291f5a`。
- demo-复核/demo-复核.pdf SHA-256 `16fd56a93e17731949307e794683bd97835fc26de2a236d56409835ec6a54b6c`。
