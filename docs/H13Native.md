# H13 十二孔板原生证据

仅验证 SOLIDWORKS 2021 SP5.1 单实体样件建模、配置属性、保存重开和孔口绑定。背视、剖视的部分进展仍来自 465d47e 的布局检查，详见 tests/geometry/MixedHoleCases.cs。未验证余厚独立读数、工程图关联更新、打印或工程师包。

## 第 10 轮

- 源码 fd19547，模式 h13，运行编号 72706c9787224ff88abddd0a4bd28df6。
- 探针 SHA-256 为 3447f4077816913a70227a247e9d071fd6f8dad007980c5aa085979fa7e84fe2。
- 样件 SHA-256 为 9fbccf8cf4f1ea87a8e4b3fe0bf3d76ede5b98bfb9ebc374918735ec74d7db44。
- 原始 output.log SHA-256 为 25e25cc53a4abd1e9bde64a9adfda7d219afa4575cd89ee772d0630d5a93f197。
- 逐孔检查 12 个轴心和截面。H10 与 H11 向导读数均为 M10 6H、底孔 8.5 mm。H10 结束条件 1，深度字段 0，清单全深 20 mm。H11 结束条件 0，螺纹深度 12 mm，钻孔直段 16 mm。螺距依据 examples/H13.properties。重开绑定 12 项，CAD 退出码 0，无残留。
- 宿主控制器在保存报告后出现 shell 引号解析错误，退出码 2。运行中编辑过脚本。前后两个版本各自通过 bash -n。保留此异常，不能作为端到端脚本成功证据。下一轮短测须固定控制器版本。

## 复核

在持有脱敏样件和原始报告的测试主机运行以下命令。校验材料留在本地，公开库只保留摘要和复核脚本。

```bash
python3 tests/h13_proof.py reports/runs/h13-72706c9787224ff88abddd0a4bd28df6
python3 tests/h13_proof.py reports/runs/h13-16f20bfc826949679ebf762f4b458373
```

第 9 轮为另一探针，详见 V1.md。两次均使用独立样件，不能代替在同一工程图重复执行。
